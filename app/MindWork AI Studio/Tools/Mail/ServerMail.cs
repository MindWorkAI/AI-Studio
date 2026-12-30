using MailKit;

namespace AIStudio.Tools.Mail;

/// <summary>
/// A mail as the server delivered it, before anybody turned it into something to read.
/// </summary>
/// <param name="Summary">The header block, the structure, and the arrival time of the mail.</param>
/// <param name="TextParts">The text parts, or null when the mail is encrypted.</param>
public sealed record ServerMail(IMessageSummary Summary, MailTextParts? TextParts);