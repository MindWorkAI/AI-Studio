namespace AIStudio.Tools.Services.MailboxChanges;

/// <summary>
/// A mail in one folder, to be changed there.
/// </summary>
/// <param name="MailId">The id of the mail.</param>
/// <param name="Uid">Its UID in the folder.</param>
internal sealed record MailChangeItem(string MailId, long Uid)
{
    /// <summary>
    /// When the mail arrived at the server, or null when the index no longer knows it.
    /// </summary>
    public DateTimeOffset? ReceivedAtUtc { get; init; }

    /// <summary>
    /// Whether the index knows that the mail lies in this folder. It forgot mails which left the index.
    /// </summary>
    public bool IsIndexed { get; init; } = true;

    /// <summary>
    /// Whether the index forgets the mail with the change.
    /// </summary>
    public bool LeavesIndex { get; init; }

    /// <summary>
    /// Whether the mail lies in yet another folder of the user, where it stays.
    /// </summary>
    public bool LiesElsewhere { get; init; }

    /// <summary>
    /// The UID by which the undone batch knows the mail, cf. MailChangeStep.UndoesBatchId, or null.
    /// </summary>
    public long? UndoesUid { get; init; }
}