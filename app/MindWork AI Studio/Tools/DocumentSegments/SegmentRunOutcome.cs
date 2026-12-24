namespace AIStudio.Tools.DocumentSegments;

/// <summary>
/// Whether a model changed the text of a document, and if not, why there is no new document to save.
/// </summary>
public enum SegmentRunOutcome
{
    /// <summary>
    /// At least one segment got new words of a model.
    /// </summary>
    CHANGED,

    /// <summary>
    /// A model answered, but left every segment as it was, e.g., a correction which found no mistake.
    /// </summary>
    NOTHING_CHANGED,

    /// <summary>
    /// No model gave a usable answer, for any segment.
    /// </summary>
    NO_USABLE_ANSWER,

    /// <summary>
    /// Nothing was left for a model once the filter had removed the suspicious passages.
    /// </summary>
    ONLY_SUSPICIOUS_CONTENT,
}