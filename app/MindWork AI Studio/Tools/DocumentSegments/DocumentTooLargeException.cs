namespace AIStudio.Tools.DocumentSegments;

/// <summary>
/// A document is larger than its format reads, see IDocumentSegmentFormat.MaxFileSize.
/// </summary>
/// <remarks>
/// The format would hold the whole document in memory many times over while reading and writing it, so it refuses
/// the document before reading a single byte.
/// </remarks>
/// <param name="path">The document.</param>
/// <param name="maxSize">The size of the largest document the format reads, in bytes.</param>
public sealed class DocumentTooLargeException(string path, long maxSize) : Exception($"The document '{path}' is larger than {maxSize} bytes, the limit of its format.")
{
    /// <summary>
    /// The size of the largest document the format reads, in bytes.
    /// </summary>
    public long MaxSize => maxSize;
}