namespace AIStudio.Tools.DocumentSegments;

/// <summary>
/// What a format writes in place of a segment.
/// </summary>
/// <param name="Text">The new text with tags.</param>
/// <param name="Source">The text the new one came from, whose tags it should hold: that of the segment, or the one with notices in place of suspicious passages.</param>
/// <param name="IsTransformed">Whether a model wrote the text. Otherwise, apart from the notices, the words are those of the document, in their language.</param>
public sealed record SegmentReplacement(string Text, TaggedText Source, bool IsTransformed);