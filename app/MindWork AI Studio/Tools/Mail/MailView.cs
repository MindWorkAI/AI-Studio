using AIStudio.Tools.Databases.IndexStore;

namespace AIStudio.Tools.Mail;

/// <summary>
/// One mail as the user reads it, whether it came from the server or from the index.
/// </summary>
/// <remarks>
/// This is for the eyes of the user, never for a model: from the server, nothing of it went through
/// the prompt injection filter.
/// </remarks>
/// <param name="Subject">The subject on one line, empty when the mail has none.</param>
/// <param name="Addresses">The addresses from the header, grouped by their role.</param>
/// <param name="SentAt">When the sender says the mail was written, or null when it does not say so readably.</param>
/// <param name="ReceivedAt">When the mail arrived at the server, or null when the server did not say so.</param>
/// <param name="Importance">How important the sender marked the mail.</param>
/// <param name="EncryptionKind">How the content is encrypted, NONE when it is readable.</param>
/// <param name="Attachments">The attachments, in their order.</param>
/// <param name="Body">The text of the mail without any image, empty when it is encrypted or has none.</param>
/// <param name="BodySource">Which part of the mail the text comes from. From HTML, the text is Markdown.</param>
/// <param name="HtmlBody">The HTML part, for showing the mail again with images, even when the text comes from the plain text part since the HTML holds nothing but images. Null when there is none, or when the mail comes from the index, which keeps only the text.</param>
/// <param name="Images">The images a reader of the HTML part would see.</param>
/// <param name="IsTextTooLarge">Whether the text is missing because it is too large to fetch.</param>
public sealed record MailView(
    string Subject,
    IReadOnlyList<MailAddressRecord> Addresses,
    DateTimeOffset? SentAt,
    DateTimeOffset? ReceivedAt,
    MailImportance Importance,
    MailEncryptionKind EncryptionKind,
    IReadOnlyList<MailViewAttachment> Attachments,
    string Body,
    MailBodySource BodySource,
    string? HtmlBody,
    IReadOnlyList<MailImageReference> Images,
    bool IsTextTooLarge);