using AIStudio.Tools.Databases.ProvenanceStore;
using AIStudio.Tools.PluginSystem;

namespace AIStudio.Tools.Services.MailboxChanges;

/// <summary>
/// Tells the user what the AI changed in a mailbox, and what came of undoing it.
/// </summary>
/// <remarks>
/// The numbers stand behind a colon rather than within a sentence, so that no language needs a text of its own for a
/// single mail.
/// </remarks>
internal static class MailboxChangeTexts
{
    private static string TB(string fallbackEN) => I18N.I.T(fallbackEN, typeof(MailboxChangeTexts).Namespace, nameof(MailboxChangeTexts));

    /// <summary>
    /// What became of the mails.
    /// </summary>
    /// <param name="action">What the AI did.</param>
    public static string DescribeAction(MailChangeAction action) => action switch
    {
        { IsDeletion: true, TargetFolderPath: { } folderPath } => string.Format(TB("Deleted, and kept in the folder '{0}'"), folderPath),
        { TargetFolderPath: { } folderPath } => string.Format(TB("Moved into the folder '{0}'"), folderPath),
        { SetSeen: true, SetFlagged: true } => TB("Marked as read and flagged"),
        { SetSeen: true, SetFlagged: false } => TB("Marked as read, and the flag removed"),
        { SetSeen: false, SetFlagged: true } => TB("Marked as unread and flagged"),
        { SetSeen: false, SetFlagged: false } => TB("Marked as unread, and the flag removed"),
        { SetSeen: true } => TB("Marked as read"),
        { SetSeen: false } => TB("Marked as unread"),
        { SetFlagged: true } => TB("Flagged"),
        _ => TB("Flag removed"),
    };

    /// <summary>
    /// In which mailbox how many mails changed, and how many of them changed back since.
    /// </summary>
    /// <param name="overview">The change.</param>
    /// <param name="mailboxName">The name of the mailbox, or null when it is no longer configured.</param>
    public static IEnumerable<string> DescribeMails(MailboxChangeOverview overview, string? mailboxName)
    {
        yield return mailboxName is null
            ? TB("The mailbox is no longer configured.")
            : string.Format(TB("Mailbox: {0}"), mailboxName);

        yield return string.Format(TB("Mails: {0}"), Number(overview.UndoableCount + overview.Count(MailChangeState.UNDONE)));
        if (overview.Count(MailChangeState.UNDONE) is > 0 and var undoneCount)
            yield return string.Format(TB("Changed back: {0}"), Number(undoneCount));

        if (overview.Count(MailChangeState.PENDING) is > 0 and var pendingCount)
            yield return string.Format(TB("Unclear, since AI Studio was interrupted: {0}"), Number(pendingCount));
    }

    /// <summary>
    /// How far a change has got.
    /// </summary>
    /// <param name="progress">The progress.</param>
    public static string DescribeProgress(MailboxChangeProgress progress) => progress switch
    {
        { IsWaiting: true } => DescribeWaiting(),
        _ => string.Format(TB("Changing mails: {0} of {1}"), Number(progress.DoneCount), Number(progress.TotalCount)),
    };

    /// <summary>
    /// How far undoing a change has got.
    /// </summary>
    /// <param name="progress">The progress.</param>
    public static string DescribeUndoProgress(MailboxChangeProgress progress) => progress switch
    {
        { IsWaiting: true } => DescribeWaiting(),
        _ => string.Format(TB("Changing back: {0} of {1}"), Number(progress.DoneCount), Number(progress.TotalCount)),
    };

    /// <summary>
    /// Asks the user whether to undo a change.
    /// </summary>
    /// <param name="action">What the AI did.</param>
    /// <param name="preview">What undoing it would do.</param>
    /// <returns>The question and the numbers, as Markdown. It holds no text of others.</returns>
    public static string AskToUndo(MailChangeAction action, MailboxUndoPreview preview)
    {
        var lines = new List<string>
        {
            action.MovesMails
                ? TB("Should AI Studio move these mails back into the folders they came from?")
                : TB("Should AI Studio mark these mails again the way they were before?"),
            string.Empty,
            $"- {string.Format(TB("Mails: {0}"), Number(preview.MailCount))}",
        };

        if (preview.MovedOnCount > 0)
            lines.Add($"- {string.Format(TB("Meanwhile in another folder, where they stay: {0}"), Number(preview.MovedOnCount))}");

        if (preview.ForgottenCount > 0)
            lines.Add($"- {string.Format(TB("No longer in the index: {0}. AI Studio embeds these mails again afterward, which takes a while and may cost money, depending on the embedding provider."), Number(preview.ForgottenCount))}");

        return string.Join('\n', lines);
    }

    /// <summary>
    /// What came of undoing a change, unless every mail is back.
    /// </summary>
    /// <remarks>
    /// A mail which was as before already counts as changed back.
    /// </remarks>
    /// <param name="outcome">The outcome.</param>
    /// <returns>Why it ended early, if it did, and which mails did not change back. Empty when there is nothing to say.</returns>
    public static IReadOnlyList<string> DescribeUndoOutcome(MailboxChangeOutcome outcome)
    {
        string?[] sentences =
        [
            outcome.Status is MailboxChangeStatus.STOPPED ? TB("Changing the mails back was stopped.") : DescribeFailure(outcome.Status),
            Left(TB("No longer where AI Studio had left them: {0}"), MailChangeResult.NOT_FOUND, MailChangeResult.FOLDER_MISSING, MailChangeResult.OUTSIDE_ROOT),
            Left(TB("Not changed by the mail server: {0}"), MailChangeResult.FOLDER_READ_ONLY, MailChangeResult.REFUSED),
            Left(TB("Copied back, but also left in the other folder by the mail server: {0}"), MailChangeResult.COPIED_ONLY),
            Left(TB("Impossible to tell apart before the next update of the index: {0}"), MailChangeResult.INDEX_OUTDATED),
            Left(TB("Unclear, since the connection broke: {0}"), MailChangeResult.UNCERTAIN),
            Left(TB("Not changed back yet: {0}"), MailChangeResult.NOT_REACHED),
        ];

        return sentences.OfType<string>().ToList();

        string? Left(string text, params MailChangeResult[] results) => results.Sum(outcome.Count) is > 0 and var count ? string.Format(text, Number(count)) : null;
    }

    /// <summary>
    /// What kept a change from its end.
    /// </summary>
    /// <param name="status">How the change ended.</param>
    /// <returns>The reason, or null when nothing went wrong.</returns>
    public static string? DescribeFailure(MailboxChangeStatus status) => status switch
    {
        MailboxChangeStatus.DONE or MailboxChangeStatus.STOPPED => null,
        MailboxChangeStatus.BUSY => TB("The mailbox was in use for too long, e.g., for an update of its index or for a backup."),
        MailboxChangeStatus.NOT_UNDOABLE => TB("AI Studio could not note what it was about to do, so it did nothing."),
        MailboxChangeStatus.SERVER_NOT_ALLOWED => TB("The organization does not allow the mail server of this mailbox."),
        MailboxChangeStatus.SIGN_IN_REFUSED => TB("The mail server rejected the username or the password."),
        MailboxChangeStatus.PASSWORD_UNREADABLE => TB("The password of the mailbox could not be read from the operating system."),
        MailboxChangeStatus.CONNECTION_FAILED => TB("The connection to the mail server failed."),
        MailboxChangeStatus.MOVING_NOT_SUPPORTED => TB("The mail server cannot move single mails safely."),
        MailboxChangeStatus.TARGET_NOT_AVAILABLE => TB("The mails cannot be moved into this folder, e.g., because it no longer exists on the mail server."),
        MailboxChangeStatus.DELETION_FOLDER_NOT_CHOSEN => TB("The mail server has a folder which shows all mails, so the mails which the AI deletes have to go into the trash. The settings of the mailbox do not name the trash yet."),
        MailboxChangeStatus.DELETION_FOLDER_MISSING => TB("The folder for deleted mails no longer exists on the mail server. The settings of the mailbox can name another one."),
        MailboxChangeStatus.DELETION_FOLDER_UNSUITABLE => TB("The folder for deleted mails cannot take them, e.g., because AI Studio indexes it. The settings of the mailbox can name another one."),
        MailboxChangeStatus.SERVER_REFUSED => TB("The mail server reported an error, e.g., because the mailbox is full."),
        MailboxChangeStatus.FOLDER_NAME_INVALID => TB("The mail server does not allow this name for a folder, e.g., because it contains the character which separates the folders of a path."),
        MailboxChangeStatus.FOLDER_NAME_TAKEN => TB("There is already a folder with this name in the same place."),
        MailboxChangeStatus.FOLDER_NAME_RESERVED => TB("This name is reserved, since the settings of a mailbox rely on a folder with this name, e.g., for the mails which the AI deletes."),
        MailboxChangeStatus.FOLDER_NOT_AVAILABLE => TB("The folder no longer exists on the mail server, or AI Studio may not change anything there."),
        MailboxChangeStatus.FOLDER_KEEPS_NAME => TB("This folder keeps its name, since the mail server or the settings of a mailbox rely on it or on a folder inside it. Examples are the inbox, the folder for sent mails, and the trash."),
        MailboxChangeStatus.FOLDER_REFUSED => TB("The mail server did not change the folders, e.g., because the user may not do so in this place."),
        MailboxChangeStatus.FOLDER_UNCERTAIN => TB("The connection to the mail server broke, so it is unclear whether the mail server changed the folder."),
        _ => TB("The mailbox or its index cannot be reached right now."),
    };

    private static string DescribeWaiting() => TB("Waiting for the mailbox, which is in use, e.g., for an update of its index.");

    private static string Number(int number) => number.ToString("N0", I18N.I.Culture);
}