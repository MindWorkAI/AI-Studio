namespace AIStudio.Tools.Mail;

/// <summary>
/// Tells the kind of an image by how its content begins.
/// </summary>
/// <remarks>
/// The type which a mail or a server names for an image is only a claim. An SVG image is not among
/// the kinds: it is a document with text, links, and addresses of its own rather than a picture.
/// </remarks>
public static class RasterImageSignature
{
    private static readonly byte[] PNG = [0x89, (byte)'P', (byte)'N', (byte)'G', (byte)'\r', (byte)'\n', 0x1A, (byte)'\n'];

    private static readonly byte[] JPEG = [0xFF, 0xD8, 0xFF];

    /// <summary>
    /// Reads the media type of an image.
    /// </summary>
    /// <param name="content">The content of the image, or at least its first twelve bytes.</param>
    /// <returns>The media type, or null when it is neither a PNG, nor a JPEG, nor a GIF, nor a WebP image.</returns>
    public static string? ReadMediaType(ReadOnlySpan<byte> content)
    {
        if (content.StartsWith(PNG))
            return "image/png";

        if (content.StartsWith(JPEG))
            return "image/jpeg";

        if (content.StartsWith("GIF87a"u8) || content.StartsWith("GIF89a"u8))
            return "image/gif";

        if (content.Length >= 12 && content.StartsWith("RIFF"u8) && content[8..].StartsWith("WEBP"u8))
            return "image/webp";

        return null;
    }
}