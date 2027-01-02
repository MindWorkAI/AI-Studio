using AIStudio.Settings.DataModel;
using AIStudio.Tools.Databases.IndexStore;
using AIStudio.Tools.Mail;
using AIStudio.Tools.PluginSystem;

namespace AIStudio.Tools.ToolCallingSystem.ToolCallingImplementations.Mailboxes;

/// <summary>
/// The sentences with which the mail tools describe their calls for the user who confirms them.
/// </summary>
/// <remarks>
/// Searching and counting take the same conditions, see MailToolArguments, so both describe them the same way: one
/// sentence per condition, each of them whole, so that every language can word it as it needs.
/// </remarks>
internal static class MailCallSentences
{
    private static string TB(string fallbackEN) => I18N.I.T(fallbackEN, typeof(MailCallSentences).Namespace, nameof(MailCallSentences));

    /// <summary>
    /// The names of the mailboxes, as the user gave them.
    /// </summary>
    public static ToolCallValue Mailboxes(IReadOnlyList<DataSourceMailbox> mailboxes) => ToolCallValue.List([..mailboxes.Select(mailbox => mailbox.Name)]);

    /// <summary>
    /// Says who sent a mail, and when it arrived.
    /// </summary>
    /// <param name="mail">The mail.</param>
    /// <param name="timeZone">The time zone of the user, in which the point in time is shown.</param>
    public static ToolCallSentence DescribeOrigin(MailSummary mail, TimeZoneInfo timeZone)
    {
        var received = DateAndTime(mail.ReceivedAtUtc, timeZone);
        return mail.Addresses.FirstOrDefault(address => address.Role is MailAddressRole.FROM) is { } sender
            ? new(TB("The mail is from {0} and was received on {1}."), [ToolCallValue.Of(MailToolResults.FormatAddress(sender)), received])
            : new(TB("The mail was received on {0}."), [received]);
    }

    /// <summary>
    /// One sentence for each condition the mails have to meet, none without any condition.
    /// </summary>
    /// <param name="conditions">The conditions, as MailToolArguments.ReadConditions read them.</param>
    /// <param name="timeZone">The time zone of the user, in which the points in time are shown.</param>
    public static IEnumerable<ToolCallSentence> DescribeConditions(MailConditions conditions, TimeZoneInfo timeZone)
    {
        var filter = conditions.Filter;
        if (filter.From is { } from)
            yield return new(TB("The address or the name of the sender has to contain '{0}'."), [ToolCallValue.Of(from)]);

        if (filter.To is { } to)
            yield return new(TB("The address or the name of a recipient has to contain '{0}'."), [ToolCallValue.Of(to)]);

        if (filter.ReceivedSinceUtc is { } since)
            yield return new(TB("The mails have to be received on {0} or later."), [PointInTime(since, timeZone)]);

        if (filter.ReceivedBeforeUtc is { } before)
            yield return new(TB("The mails have to be received before {0}."), [PointInTime(before, timeZone)]);

        if (filter.IsUnread is { } isUnread)
            yield return new(isUnread ? TB("The mails have to be unread.") : TB("The mails have to be read already."));

        if (filter.IsFlagged is { } isFlagged)
            yield return new(isFlagged ? TB("The mails have to be flagged.") : TB("The mails must not be flagged."));

        if (filter.IsEncrypted is { } isEncrypted)
            yield return new(isEncrypted ? TB("The mails have to be encrypted.") : TB("The mails must not be encrypted."));

        if (filter.Importance is { } importance)
            yield return new(importance switch
            {
                MailImportance.LOW => TB("The sender has to have marked the mails as of low importance."),
                MailImportance.HIGH => TB("The sender has to have marked the mails as of high importance."),
                _ => TB("The mails have to be of normal importance."),
            });

        if (filter.HasAttachments is { } hasAttachments)
            yield return new(hasAttachments ? TB("The mails have to have attachments.") : TB("The mails must not have any attachments."));

        if (conditions.Folder is { } folder)
            yield return new(TB("The mails have to lie in the folder '{0}', not in one of its subfolders."), [ToolCallValue.Of(folder)]);

        if (conditions.SpecialFolder is MailFolderSpecialUse.SENT)
            yield return new(TB("The mails have to lie in the folder of the sent mails."));

        if (conditions.SpecialFolder is MailFolderSpecialUse.DRAFTS)
            yield return new(TB("The mails have to lie in the folder of the drafts."));
    }

    /// <summary>
    /// A point in time in the time zone of the user, written the way the language in use writes it: the date alone
    /// when it is the beginning of a day, as when the model named only a date.
    /// </summary>
    /// <param name="utc">The point in time.</param>
    /// <param name="timeZone">The time zone of the user.</param>
    public static ToolCallValue PointInTime(DateTimeOffset utc, TimeZoneInfo timeZone)
    {
        var local = TimeZoneInfo.ConvertTime(utc, timeZone);
        return ToolCallValue.Of(local.TimeOfDay == TimeSpan.Zero ? local.ToString("d", I18N.I.Culture) : local.ToString("g", I18N.I.Culture));
    }

    /// <summary>
    /// A point in time in the time zone of the user, with the date and the time of day.
    /// </summary>
    /// <param name="utc">The point in time.</param>
    /// <param name="timeZone">The time zone of the user.</param>
    public static ToolCallValue DateAndTime(DateTimeOffset utc, TimeZoneInfo timeZone) => ToolCallValue.Of(TimeZoneInfo.ConvertTime(utc, timeZone).ToString("g", I18N.I.Culture));
}