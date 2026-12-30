namespace AIStudio.Tools.Mail;

/// <summary>
/// An attachment as the viewer names it.
/// </summary>
/// <param name="Name">The file name, empty when the mail gives none.</param>
/// <param name="SizeBytes">About how large the file is, cf. MailAttachmentRules.EstimateDecodedSize.</param>
public sealed record MailViewAttachment(string Name, long SizeBytes);