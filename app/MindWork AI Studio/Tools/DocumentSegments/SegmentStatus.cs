namespace AIStudio.Tools.DocumentSegments;

/// <summary>
/// What became of a segment.
/// </summary>
public enum SegmentStatus
{
    /// <summary>
    /// A model worked on the segment, e.g., translated it.
    /// </summary>
    TRANSFORMED,

    /// <summary>
    /// The prompt injection filter left nothing for a model to work on, so the segment never reached one.
    /// </summary>
    FILTERED,

    /// <summary>
    /// No model delivered a result for the segment, so it keeps its words.
    /// </summary>
    FAILED,
}