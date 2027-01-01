using AIStudio.Chat;
using AIStudio.Tools.Mail;
using AIStudio.Tools.PluginSystem;
using AIStudio.Tools.Services.MailboxChanges;
using AIStudio.Tools.ToolCallingSystem.ToolCallingImplementations.Mailboxes;

namespace AIStudio.Tools.ToolCallingSystem.ToolCallingImplementations.MailboxChanges;

/// <summary>
/// Says what a call of Mark Mails, Move Mails, or Delete Mails is about to do, for the user who confirms it.
/// </summary>
/// <remarks>
/// The numbers stand behind a colon rather than within a sentence, so that no language needs a text of its own for a
/// single mail.
/// </remarks>
internal static class MailChangeSentences
{
    private static string TB(string fallbackEN) => I18N.I.T(fallbackEN, typeof(MailChangeSentences).Namespace, nameof(MailChangeSentences));

    /// <summary>
    /// How much of a subject the confirmation shows.
    /// </summary>
    private const int MAX_SUBJECT_CHARACTERS = 100;

    /// <summary>
    /// Describes a call.
    /// </summary>
    /// <param name="call">What the model asked for.</param>
    /// <param name="prepared">Which mails that changes.</param>
    /// <param name="subjects">The subjects of these mails, or of the first ones when there are many.</param>
    /// <param name="mayAllowForChat">Whether the user may allow the tool for the rest of the chat.</param>
    /// <param name="timeZone">The time zone of the user, in which the points in time are shown.</param>
    public static IReadOnlyList<ToolCallSentence> Describe(MailChangeCall call, PreparedMailChange prepared, IReadOnlyList<string> subjects, bool mayAllowForChat, TimeZoneInfo timeZone)
    {
        var changes = prepared.Mailboxes.Where(change => change.Request.MailIds.Count > 0).ToList();
        List<ToolCallSentence> sentences =
        [
            ..DescribeAction(call, changes),
            ..MailCallSentences.DescribeConditions(call.Conditions, timeZone),
            new(TB("Number of mails which change: {0}."), [ToolCallValue.Of(prepared.MailCount)]),
            new(subjects.Count < prepared.MailCount ? TB("Some of these mails: {0}.") : TB("These mails: {0}."), [ToolCallValue.List([..subjects.Select(DescribeSubject)])]),
        ];

        AddCount(TB("Mails which are already as requested: {0}."), prepared.Mailboxes.Sum(change => change.Preview.Count(MailChangeResult.ALREADY_DONE)));
        AddCount(TB("Mails outside the folder in which AI Studio may change mails, so that they stay as they are: {0}."), prepared.Mailboxes.Sum(change => change.Preview.Count(MailChangeResult.OUTSIDE_ROOT)));
        AddCount(TB("Mails which the AI asked for, but which no longer exist: {0}."), prepared.UnknownMailIds.Count);
        AddCount(TB("Mails which AI Studio cannot find any more afterward, because they are older than the period it searches: {0}."), prepared.Mailboxes.Sum(change => change.Preview.LeavingIndexCount));

        if (call is { IsDeletion: true, Conditions.NamesFolder: true })
            sentences.Add(new(TB("Mails which also lie in another folder stay there.")));

        // Many servers empty the trash on their own, and the user may empty any folder:
        sentences.Add(new(call.IsDeletion ? TB("The mails can be brought back below the answer as long as they lie in the folder for deleted mails.") : TB("The change can be undone below the answer.")));
        if (mayAllowForChat)
            sentences.Add(new(TB("Allowing this for the whole chat covers every later change of this kind, even of many mails at once.")));

        return sentences;

        void AddCount(string template, int count)
        {
            if (count > 0)
                sentences.Add(new(template, [ToolCallValue.Of(count)]));
        }
    }

    private static IEnumerable<ToolCallSentence> DescribeAction(MailChangeCall call, IReadOnlyList<PreparedMailboxChange> changes)
    {
        var mailboxes = changes.Select(change => change.Mailbox).ToList();
        if (call.IsDeletion)
        {
            yield return new(TB("The AI wants to delete mails of the mailbox '{0}'."), [MailCallSentences.Mailboxes(mailboxes)]);
            yield return new(TB("AI Studio moves the mails into the folder '{0}' and removes none of them for good."), [ToolCallValue.Of(MailDeletionFolder.GetName(mailboxes[0]))]);
            yield break;
        }

        if (changes[0].Request.Action is { TargetFolderPath: { } targetFolderPath })
        {
            yield return new(TB("The AI wants to move mails of the mailbox '{0}' into the folder '{1}'."), [MailCallSentences.Mailboxes(mailboxes), ToolCallValue.Of(targetFolderPath)]);
            yield break;
        }

        yield return new(mailboxes.Count is 1 ? TB("The AI wants to mark mails in the mailbox '{0}'.") : TB("The AI wants to mark mails in the mailboxes {0}."), [MailCallSentences.Mailboxes(mailboxes)]);
        if (call.SetRead is { } setRead)
            yield return new(setRead ? TB("The mails get marked as read.") : TB("The mails get marked as unread."));

        if (call.SetFlagged is { } setFlagged)
            yield return new(setFlagged ? TB("The mails get flagged.") : TB("The mails lose their flag."));
    }

    private static string DescribeSubject(string subject) => string.IsNullOrWhiteSpace(subject) ? TB("(no subject)") : subject.Trim().Shorten(MAX_SUBJECT_CHARACTERS);
}