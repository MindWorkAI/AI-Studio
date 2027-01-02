namespace AIStudio.Tools.Mail.Trust;

/// <summary>
/// Something AI Studio noticed about a mail by itself.
/// </summary>
/// <remarks>
/// Both texts come from the mail, so whoever wrote it chose them. They are shown as plain text only, and a model reads them
/// only after the prompt injection filter.
/// </remarks>
/// <param name="Kind">What was noticed.</param>
/// <param name="Subject">What it is about, e.g., a domain, see MailTrustSignalKind.</param>
/// <param name="Reference">What it is compared with, e.g., the known domain, or empty.</param>
public sealed record MailTrustSignal(MailTrustSignalKind Kind, string Subject, string Reference = "");