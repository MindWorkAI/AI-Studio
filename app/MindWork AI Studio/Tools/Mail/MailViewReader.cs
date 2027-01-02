using System.Text;

using AIStudio.Tools.Databases.IndexStore;

using MailKit;

using MimeKit;

namespace AIStudio.Tools.Mail;

/// <summary>
/// Turns a mail into what the viewer shows, from the server as well as from the index.
/// </summary>
/// <remarks>
/// Both read the header block the server delivered, so that a mail looks the same either way.
/// </remarks>
public static class MailViewReader
{
    private const string HTML_CONTENT_TYPE = "text/html";

    /// <summary>
    /// Reads a mail which was just fetched from its server.
    /// </summary>
    /// <param name="mail">The mail.</param>
    /// <returns>The mail as the user reads it.</returns>
    public static MailView FromServer(ServerMail mail)
    {
        var source = MailSummaryReader.ReadTextSource(mail.Summary, mail.TextParts);
        var text = MailTextBuilder.Build(source);
        var isReadable = text.EncryptionKind is MailEncryptionKind.NONE;
        var htmlBody = isReadable ? source.HtmlBody : null;

        return new(
            text.Subject,
            MailSummaryReader.ReadAddresses(source.Headers),
            MailHeaders.ReadDate(source.Headers),
            mail.Summary.InternalDate,
            text.Importance,
            text.EncryptionKind,
            isReadable ? MailSummaryReader.ReadAttachments(mail.Summary).Select(ReadAttachment).ToList() : [],
            text.Body,
            text.BodySource,
            htmlBody,
            htmlBody is null ? [] : MailHtmlConverter.FindImages(htmlBody),
            isReadable && text.BodySource is MailBodySource.NONE && IsAnyTextTooLarge(mail));
    }

    /// <summary>
    /// Reads a mail as the last sync left it in the index.
    /// </summary>
    /// <remarks>
    /// The text went through the prompt injection filter then, so a passage may be missing, and none
    /// of the images is known.
    /// </remarks>
    /// <param name="mail">The mail.</param>
    /// <returns>The mail as the user reads it.</returns>
    public static MailView FromIndex(MailRecord mail)
    {
        var headers = ReadHeaders(mail);
        var body = mail.Parts.FirstOrDefault(part => part.Kind is MailPartKind.BODY);
        return new(
            MailTextNormalization.NormalizeHeaderValue(headers[HeaderId.Subject]),
            mail.Addresses,
            MailHeaders.ReadDate(headers) ?? mail.SentAtUtc,
            mail.ReceivedAtUtc,
            mail.Importance,
            mail.EncryptionKind,
            mail.Parts.Where(part => part.Kind is MailPartKind.ATTACHMENT).Select(ReadAttachment).ToList(),
            body?.Text ?? string.Empty,
            body switch
            {
                null or { Text: null } => MailBodySource.NONE,

                // Servers write the type as they like, e.g., "TEXT/HTML":
                _ when body.ContentType.Equals(HTML_CONTENT_TYPE, StringComparison.OrdinalIgnoreCase) => MailBodySource.HTML,

                _ => MailBodySource.PLAIN_TEXT,
            },
            null,
            [],
            false);
    }

    /// <summary>
    /// Reads the header block of a mail as the index holds it.
    /// </summary>
    /// <param name="mail">The mail.</param>
    /// <returns>The header block, empty when the index holds none or it cannot be read.</returns>
    public static HeaderList ReadHeaders(MailRecord mail) => ReadHeaders(mail.Parts.FirstOrDefault(part => part.Kind is MailPartKind.HEADERS)?.Text);

    /// <summary>
    /// Reads a header block as the index holds it.
    /// </summary>
    /// <param name="headerBlock">The text of the header block, or null when the index holds none.</param>
    /// <returns>The header block, empty when there is none or it cannot be read.</returns>
    public static HeaderList ReadHeaders(string? headerBlock)
    {
        if (string.IsNullOrEmpty(headerBlock))
            return [];

        try
        {
            using var stream = new MemoryStream(Encoding.UTF8.GetBytes(headerBlock));
            return HeaderList.Load(stream);
        }
        catch (FormatException)
        {
            // Without its subject and its date, the mail can still be read:
            return [];
        }
    }

    private static MailViewAttachment ReadAttachment(BodyPartBasic part) => new(MailTextNormalization.NormalizeHeaderValue(part.FileName), MailAttachmentRules.EstimateDecodedSize(part));

    /// <remarks>
    /// The index keeps the size as the attachment travels, but not its encoding. Everything but text
    /// travels in Base64, which makes it a third larger, cf. MailAttachmentRules.EstimateDecodedSize.
    /// </remarks>
    private static MailViewAttachment ReadAttachment(MailPartRecord part) => new(part.Name, part.ContentType.StartsWith("text/", StringComparison.OrdinalIgnoreCase) ? part.PartSize : part.PartSize / 4L * 3L);

    private static bool IsAnyTextTooLarge(ServerMail mail) =>
        mail.Summary.HtmlBody?.Octets > ImapMailboxConnector.MAX_TEXT_PART_BYTES ||
        mail.Summary.TextBody?.Octets > ImapMailboxConnector.MAX_TEXT_PART_BYTES;
}