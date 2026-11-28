namespace AIStudio.Tools.DocumentSegments;

/// <summary>
/// How large a document may be for a format which holds the whole document in memory, as the memory of this
/// computer allows, see IDocumentSegmentFormat.MaxFileSize.
/// </summary>
/// <remarks>
/// <para>
/// Such a format takes many times the size of a document while reading and writing it, as bytes, as text, as the
/// tree of its parser, and for the new words: its memory factor, measured with dense documents of many short
/// paragraphs. The document may take a quarter of the memory of the computer; the rest belongs to the system, to
/// other programs, to AI Studio itself, and maybe to a local model. A Raspberry Pi with 4 GB thus edits a web page of
/// up to 11 MB, a computer with 16 GB one of up to 45 MB.
/// </para>
/// <para>
/// The limit is 512 MB on any computer, since .NET holds no string with more than about a billion characters, and at
/// least 1 MB, so that a message never names a limit of 0 MB.
/// </para>
/// </remarks>
public static class DocumentMemoryBudget
{
    /// <summary>
    /// The size of the largest document on any computer, in bytes.
    /// </summary>
    public const long LARGEST_FILE_SIZE = 512 * BYTES_PER_MEGABYTE;

    /// <summary>
    /// The number of bytes in a megabyte, in which the limit is counted and named.
    /// </summary>
    public const long BYTES_PER_MEGABYTE = 1024 * 1024;

    /// <summary>
    /// The part of the memory a document may take: a quarter.
    /// </summary>
    private const int SHARE_OF_MEMORY = 4;

    /// <summary>
    /// The memory to assume when .NET does not know it: as much as a small Raspberry Pi has.
    /// </summary>
    private const long ASSUMED_MEMORY = 4L * 1024 * BYTES_PER_MEGABYTE;

    /// <summary>
    /// Gets the size of the largest document of a format on this computer.
    /// </summary>
    /// <param name="memoryFactor">How many times its size a document of the format takes in memory.</param>
    /// <returns>The size in bytes, in whole megabytes.</returns>
    public static long MaxFileSize(int memoryFactor) => MaxFileSize(memoryFactor, GC.GetGCMemoryInfo().TotalAvailableMemoryBytes);

    /// <summary>
    /// Gets the size of the largest document of a format on a computer with the given memory.
    /// </summary>
    /// <param name="memoryFactor">How many times its size a document of the format takes in memory.</param>
    /// <param name="totalMemory">The memory of the computer, or the limit of its container, in bytes; 0 when unknown.</param>
    /// <returns>The size in bytes, in whole megabytes.</returns>
    public static long MaxFileSize(int memoryFactor, long totalMemory)
    {
        var memory = totalMemory > 0 ? totalMemory : ASSUMED_MEMORY;
        var megabytes = memory / SHARE_OF_MEMORY / memoryFactor / BYTES_PER_MEGABYTE;
        return Math.Clamp(megabytes * BYTES_PER_MEGABYTE, BYTES_PER_MEGABYTE, LARGEST_FILE_SIZE);
    }
}