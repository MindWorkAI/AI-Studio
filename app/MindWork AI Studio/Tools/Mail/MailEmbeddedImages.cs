using System.Diagnostics;

using AIStudio.Tools.Services.Indexing;

using MailKit;

namespace AIStudio.Tools.Mail;

/// <summary>
/// Reads the images which came with a mail: those within its HTML (data:), and those which are parts of their own (cid:).
/// </summary>
public static class MailEmbeddedImages
{
    private const string DATA_PREFIX = "data:";

    private const string CONTENT_ID_PREFIX = "cid:";

    private const string BASE64_MARK = ";base64";

    /// <summary>
    /// Reads the images which stand in the HTML itself, for which nobody has to ask the server.
    /// </summary>
    /// <param name="images">The images of the mail. The ones read here go into it.</param>
    public static void ReadFromHtml(MailImages images)
    {
        foreach (var image in images.GetMissing(MailImageKind.EMBEDDED).Where(image => image.Source.StartsWith(DATA_PREFIX, StringComparison.OrdinalIgnoreCase)))
        {
            // Four characters of Base64 hold three bytes:
            if (!images.HasRoomFor(image.Source.Length / 4L * 3L))
                images.Reject(image, MailImageIssue.TOO_LARGE);
            else if (DecodeDataUrl(image.Source) is { } content)
                images.Add(image, content);
            else
                images.Reject(image, MailImageIssue.NOT_SUPPORTED);
        }
    }

    /// <summary>
    /// Fetches the images which are parts of the mail.
    /// </summary>
    /// <remarks>
    /// The images arrive one after another, since a lease has only one connection. Once the time is
    /// up, no further one begins, so that the lease does not end in the middle of an image: that
    /// would close the connection. The images left over stay missing, and the user may ask again.
    /// </remarks>
    /// <param name="lease">The borrowed connection, with the folder of the mail open.</param>
    /// <param name="summary">The mail, cf. ServerMailReader.FindAsync.</param>
    /// <param name="images">The images of the mail. The ones fetched here go into it, also when fetching a later one fails.</param>
    /// <param name="timeLimit">How long images may begin.</param>
    /// <exception cref="MailboxConnectionException">The connection failed.</exception>
    /// <exception cref="OperationCanceledException">The caller lost interest, or the lease ended.</exception>
    public static async Task FetchAsync(MailboxLease lease, IMessageSummary summary, MailImages images, TimeSpan timeLimit)
    {
        var startTime = Stopwatch.GetTimestamp();
        var parts = summary.BodyParts.ToList();

        // One buffer serves all images. It is as large as an image may be, so nothing larger gets through, whatever the server says about the size:
        byte[]? buffer = null;
        foreach (var image in images.GetMissing(MailImageKind.EMBEDDED))
        {
            if (FindPart(parts, image.Source) is not { } part)
            {
                images.Reject(image, MailImageIssue.NOT_IN_MAIL);
                continue;
            }

            if (!images.HasRoomFor(MailAttachmentRules.EstimateDecodedSize(part)))
            {
                images.Reject(image, MailImageIssue.TOO_LARGE);
                continue;
            }

            if (Stopwatch.GetElapsedTime(startTime) >= timeLimit)
                continue;

            lease.ThrowIfStopped();
            buffer ??= new byte[MailImages.MAX_IMAGE_BYTES];
            using var content = new MemoryStream(buffer);
            try
            {
                await lease.Connector.FetchAttachmentAsync(summary.UniqueId, part, content, lease.CommandToken);
                images.Add(image, buffer.AsSpan(0, (int)content.Position));
            }
            catch (InvalidDataException)
            {
                // The image cannot be decoded:
                images.Reject(image, MailImageIssue.NOT_SUPPORTED);
            }
            catch (NotSupportedException)
            {
                // The buffer is full, and there is more to come:
                images.Reject(image, MailImageIssue.TOO_LARGE);
            }
        }
    }

    /// <summary>
    /// Finds the part of the mail which an address names, cf. RFC 2392.
    /// </summary>
    /// <remarks>
    /// The address holds the ID the way a URL does, i.e., with percent signs, which not every mail program heeds.
    /// </remarks>
    private static BodyPartBasic? FindPart(IReadOnlyList<BodyPartBasic> parts, string source)
    {
        var writtenId = source[CONTENT_ID_PREFIX.Length..];
        var contentId = Uri.UnescapeDataString(writtenId);
        return parts.FirstOrDefault(part => part.ContentId?.Trim(' ', '<', '>') is { Length: > 0 } partId && (partId == contentId || partId == writtenId));
    }

    private static byte[]? DecodeDataUrl(string address)
    {
        var contentStart = address.IndexOf(',') + 1;
        if (contentStart is 0 || !address.AsSpan(0, contentStart - 1).TrimEnd().EndsWith(BASE64_MARK, StringComparison.OrdinalIgnoreCase))
            return null;

        // Browsers read Base64 without the characters which fill it up as well:
        var base64 = string.Concat(Uri.UnescapeDataString(address[contentStart..]).Where(character => !char.IsWhiteSpace(character)));
        try
        {
            return Convert.FromBase64String(base64.PadRight((base64.Length + 3) / 4 * 4, '='));
        }
        catch (FormatException)
        {
            return null;
        }
    }
}