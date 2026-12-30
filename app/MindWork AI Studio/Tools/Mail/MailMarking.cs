namespace AIStudio.Tools.Mail;

/// <summary>
/// What a user wants to know about a mail before they open it.
/// </summary>
/// <param name="Importance">How important the sender marked the mail.</param>
/// <param name="EncryptionKind">How the content of the mail is encrypted, NONE when it is not.</param>
public readonly record struct MailMarking(MailImportance Importance, MailEncryptionKind EncryptionKind);