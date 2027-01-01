namespace AIStudio.Tools.ToolCallingSystem.ToolCallingImplementations.MailboxChanges;

/// <summary>
/// Which mails a call of Mark Mails, Move Mails, or Delete Mails changes, as the index knows them.
/// </summary>
/// <param name="Mailboxes">The mailboxes the call looked into, also those where nothing changes.</param>
/// <param name="UnknownMailIds">The mails the model named, but which lie in none of these mailboxes.</param>
/// <param name="UnconfirmedCount">How many more mails would change if the user had agreed to them, since they meet the conditions only by now.</param>
internal sealed record PreparedMailChange(IReadOnlyList<PreparedMailboxChange> Mailboxes, IReadOnlyList<string> UnknownMailIds, int UnconfirmedCount)
{
    /// <summary>
    /// How many mails change.
    /// </summary>
    public int MailCount { get; } = Mailboxes.Sum(mailbox => mailbox.Request.MailIds.Count);
}