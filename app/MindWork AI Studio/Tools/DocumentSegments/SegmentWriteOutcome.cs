namespace AIStudio.Tools.DocumentSegments;

/// <summary>
/// Whether a format wrote the new document.
/// </summary>
public enum SegmentWriteOutcome
{
    /// <summary>
    /// The new document is written.
    /// </summary>
    WRITTEN,

    /// <summary>
    /// The source changed since it was read, e.g., it holds segments the results do not know, or it changed while the
    /// format wrote, so nothing is written.
    /// </summary>
    SOURCE_CHANGED,
}