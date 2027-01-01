using AIStudio.Settings.DataModel;

namespace AIStudio.Tools.Mail;

/// <summary>
/// What the settings say about the folders of a mail account.
/// </summary>
/// <remarks>
/// The same account may be there as several mailboxes, e.g., each limited to another folder. They share
/// its folders on the server. So what one of them keeps as deleted must not turn up in the index of
/// another, and a folder one of them relies on must not change because of another.
/// </remarks>
/// <param name="RootFolders">The folders to which the mailboxes of the account are limited. One with the whole account names none.</param>
/// <param name="DeletionFolders">The folders chosen for deleted mails. A mailbox without a choice names none, cf. MailDeletionFolder.</param>
public sealed record MailAccount(IReadOnlyList<string> RootFolders, IReadOnlyList<string> DeletionFolders)
{
    /// <summary>
    /// Reads what the settings say about the account of a mailbox.
    /// </summary>
    /// <param name="mailbox">The mailbox. Its own settings count as given here, even when other ones are stored for it.</param>
    /// <param name="mailboxes">All mailboxes of the settings.</param>
    /// <returns>The account.</returns>
    public static MailAccount Of(DataSourceMailbox mailbox, IEnumerable<DataSourceMailbox> mailboxes)
    {
        var entries = mailboxes.Where(otherMailbox => otherMailbox.Id != mailbox.Id && IsSameAccount(mailbox, otherMailbox)).Append(mailbox).ToList();
        return new(GetPaths(entries.Select(entry => entry.RootFolder)), GetPaths(entries.Select(entry => entry.DeletionFolder)));
    }

    /// <summary>
    /// Whether two mailboxes sign in to the same server as the same user.
    /// </summary>
    /// <param name="mailbox">The one mailbox.</param>
    /// <param name="otherMailbox">The other mailbox.</param>
    public static bool IsSameAccount(DataSourceMailbox mailbox, DataSourceMailbox otherMailbox) =>
        mailbox.Username.Trim().Equals(otherMailbox.Username.Trim(), StringComparison.OrdinalIgnoreCase) && MailServerHosts.AreSame(mailbox.Host, otherMailbox.Host);

    private static List<string> GetPaths(IEnumerable<string> paths) => paths.Where(path => !string.IsNullOrEmpty(path)).Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal).ToList();
}