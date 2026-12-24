namespace AIStudio.Tools.DocumentSegments;

/// <summary>
/// What became of a segment, and its new text.
/// </summary>
/// <param name="Status">What became of the segment.</param>
/// <param name="Text">The new text with tags, as the model wrote it, and with a notice in place of each suspicious passage; null unless the segment was transformed.</param>
/// <param name="WithNotices">The text of the document with a notice in place of each suspicious passage, which the new document gets when there is no new text; null when the prompt injection filter found nothing suspicious.</param>
public readonly record struct SegmentOutcome(SegmentStatus Status, string? Text, TaggedText? WithNotices = null)
{
    /// <summary>
    /// A segment a model worked on.
    /// </summary>
    /// <remarks>
    /// The tags of the text may still differ from those of the source, when the model missed them twice:
    /// the format then writes the words with as much of the inline structure as fits rather than nothing.
    /// </remarks>
    /// <param name="text">The new text with tags.</param>
    public static SegmentOutcome Transformed(string text) => new(SegmentStatus.TRANSFORMED, text);

    /// <summary>
    /// A segment for which no model delivered a result.
    /// </summary>
    public static readonly SegmentOutcome FAILED = new(SegmentStatus.FAILED, null);
}