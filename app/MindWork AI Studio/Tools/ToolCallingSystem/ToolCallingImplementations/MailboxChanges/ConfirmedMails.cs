namespace AIStudio.Tools.ToolCallingSystem.ToolCallingImplementations.MailboxChanges;

/// <summary>
/// The mails which the user agreed to change, however many meet the conditions by the time the call runs.
/// </summary>
/// <remarks>
/// The id of a mail is derived from the id of its mailbox, so the ids alone tell the mails of all mailboxes apart.
/// </remarks>
/// <param name="MailIds">The ids of the mails.</param>
internal sealed record ConfirmedMails(IReadOnlySet<string> MailIds) : IToolCallScope;