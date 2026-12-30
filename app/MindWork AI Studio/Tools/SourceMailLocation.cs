namespace AIStudio.Tools;

/// <summary>
/// Which mail a source names, and in which mailbox it is.
/// </summary>
/// <param name="MailboxId">The id of the mailbox, as the settings write it.</param>
/// <param name="MailId">The id of the mail in the index.</param>
public readonly record struct SourceMailLocation(string MailboxId, string MailId);