namespace AIStudio.Tools.DocumentSegments;

/// <summary>
/// How large the text of a document may be for a format which holds it in memory, as the memory of this computer
/// allows, see IDocumentSegmentFormat.MaxTextSize.
/// </summary>
/// <remarks>
/// <para>
/// A format takes many times the size of the text of a document while reading and writing it, as bytes, as text, as
/// the tree of its parser or the DOM of the Open XML SDK, and for the new words: its memory factor, measured with
/// dense documents of many short paragraphs. The document may take a quarter of the memory of the computer; the rest
/// belongs to the system, to other programs, to AI Studio itself, and maybe to a local model. A Raspberry Pi with
/// 4 GB thus edits a web page of up to 11 MB, a computer with 16 GB one of up to 45 MB.
/// </para>
/// <para>
/// The limit is 512 MB on any computer, since .NET holds no string with more than about a billion characters, and at
/// least 1 MB, so that a message never names a limit of 0 MB.
/// </para>
/// </remarks>
public static class DocumentMemoryBudget
{
    /// <summary>
    /// The size of the largest text of a document on any computer, in bytes.
    /// </summary>
    public const long LARGEST_TEXT_SIZE = 512 * BYTES_PER_MEGABYTE;

    /// <summary>
    /// The number of bytes in a megabyte, in which the limit is counted and named.
    /// </summary>
    public const long BYTES_PER_MEGABYTE = 1024 * 1024;

    /// <summary>
    /// How many times the size of its XML an Office document takes in memory while it is read and written, see
    /// PackageSkeleton.XmlSizeOf.
    /// </summary>
    /// <remarks>
    /// The DOM of the SDK, the segments, and the new words take up to about 30 times the unpacked size of the XML, as
    /// measured with a Word document of many short paragraphs; a real presentation with videos took about 18 times. A
    /// Word or PowerPoint template takes no more while AI Studio writes into it: its DOM, and the answer, which is
    /// small next to it.
    /// </remarks>
    public const int OPEN_XML_MEMORY_FACTOR = 30;

    /// <summary>
    /// The part of the memory a document may take: a quarter.
    /// </summary>
    private const int SHARE_OF_MEMORY = 4;

    /// <summary>
    /// The memory to assume when .NET does not know it: as much as a small Raspberry Pi has.
    /// </summary>
    private const long ASSUMED_MEMORY = 4L * 1024 * BYTES_PER_MEGABYTE;

    /// <summary>
    /// Gets the size of the largest text of a document of a format on this computer.
    /// </summary>
    /// <param name="memoryFactor">How many times the size of its text a document of the format takes in memory.</param>
    /// <returns>The size in bytes, in whole megabytes.</returns>
    public static long MaxTextSize(int memoryFactor) => MaxTextSize(memoryFactor, GC.GetGCMemoryInfo().TotalAvailableMemoryBytes);

    /// <summary>
    /// Gets the size of the largest text of a document of a format on a computer with the given memory.
    /// </summary>
    /// <param name="memoryFactor">How many times the size of its text a document of the format takes in memory.</param>
    /// <param name="totalMemory">The memory of the computer, or the limit of its container, in bytes; 0 when unknown.</param>
    /// <returns>The size in bytes, in whole megabytes.</returns>
    public static long MaxTextSize(int memoryFactor, long totalMemory)
    {
        var memory = totalMemory > 0 ? totalMemory : ASSUMED_MEMORY;
        var megabytes = memory / SHARE_OF_MEMORY / memoryFactor / BYTES_PER_MEGABYTE;
        return Math.Clamp(megabytes * BYTES_PER_MEGABYTE, BYTES_PER_MEGABYTE, LARGEST_TEXT_SIZE);
    }

    /// <summary>
    /// Gets a size in whole megabytes, rounded up, so that a text just above a limit never reads as large as the limit.
    /// </summary>
    /// <param name="bytes">The size in bytes.</param>
    public static long MegabytesOf(long bytes) => (bytes + BYTES_PER_MEGABYTE - 1) / BYTES_PER_MEGABYTE;
}