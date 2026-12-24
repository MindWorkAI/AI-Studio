using System.Collections.Frozen;
using System.Diagnostics.CodeAnalysis;

namespace AIStudio.Tools.DocumentSegments;

/// <summary>
/// What became of the segments of a document, found by the text of each segment.
/// </summary>
/// <remarks>
/// The results stay unchanged once created, so that an assistant can keep them while the user saves the
/// document, maybe more than once. A segment without letters needs no result: it stays as it is anyway.
/// </remarks>
public sealed class SegmentResults
{
    private readonly FrozenDictionary<string, SegmentOutcome> outcomes;

    /// <summary>
    /// Creates the results.
    /// </summary>
    /// <param name="outcomes">What became of each segment, by its Key.</param>
    public SegmentResults(IReadOnlyDictionary<string, SegmentOutcome> outcomes) => this.outcomes = outcomes.ToFrozenDictionary(StringComparer.Ordinal);

    /// <summary>
    /// How many distinct segments ended in the given way.
    /// </summary>
    /// <param name="status">What became of the segments.</param>
    public int CountOf(SegmentStatus status) => this.outcomes.Values.Count(outcome => outcome.Status == status);

    /// <summary>
    /// How many distinct segments got a new text which differs from their source.
    /// </summary>
    /// <remarks>
    /// A model may return a text as it is, e.g., a correction which found no mistake: such a segment counts
    /// as transformed, but not as changed. Neither does a segment in which only a notice took the place of a
    /// suspicious passage, see CountWithNotices.
    /// </remarks>
    public int CountChanged() => this.outcomes.Count(entry => entry.Value is { Status: SegmentStatus.TRANSFORMED, Text: { } text } outcome && !string.Equals(text, outcome.WithNotices?.ToString() ?? entry.Key, StringComparison.Ordinal));

    /// <summary>
    /// In how many distinct segments a notice takes the place of a suspicious passage, whatever else became of them.
    /// </summary>
    public int CountWithNotices() => this.outcomes.Values.Count(outcome => outcome.WithNotices is not null);

    /// <summary>
    /// Whether a model changed the text of the document, and if not, why there is no new document to save.
    /// </summary>
    /// <remarks>
    /// A document in which nothing but notices is new counts as unchanged: the user asked for the work of a model.
    /// </remarks>
    public SegmentRunOutcome Outcome
    {
        get
        {
            if (this.CountChanged() > 0)
                return SegmentRunOutcome.CHANGED;

            if (this.CountOf(SegmentStatus.TRANSFORMED) > 0)
                return SegmentRunOutcome.NOTHING_CHANGED;

            if (this.CountOf(SegmentStatus.FAILED) > 0)
                return SegmentRunOutcome.NO_USABLE_ANSWER;

            return this.CountWithNotices() > 0 ? SegmentRunOutcome.ONLY_SUSPICIOUS_CONTENT : SegmentRunOutcome.NOTHING_CHANGED;
        }
    }

    /// <summary>
    /// Whether these results know what became of a segment.
    /// </summary>
    /// <remarks>
    /// A format checks this for every segment before it writes anything: a segment with letters which the
    /// results do not know means that the document changed since it was read.
    /// </remarks>
    /// <param name="segment">A segment of the document.</param>
    public bool Covers(DocumentSegment segment) => !segment.HasWords || this.outcomes.ContainsKey(segment.Key);

    /// <summary>
    /// Gets what a format writes in place of a segment.
    /// </summary>
    /// <param name="segment">A segment of the document.</param>
    /// <param name="replacement">The new text, or null when the segment stays as it is.</param>
    /// <returns>Whether the segment has a new text which differs from its own.</returns>
    public bool TryGetReplacement(DocumentSegment segment, [NotNullWhen(true)] out SegmentReplacement? replacement)
    {
        replacement = null;
        if (!this.outcomes.TryGetValue(segment.Key, out var outcome))
            return false;

        var isTransformed = outcome is { Status: SegmentStatus.TRANSFORMED, Text: not null };
        if ((isTransformed ? outcome.Text : outcome.WithNotices?.ToString()) is not { } text || string.Equals(text, segment.Key, StringComparison.Ordinal))
            return false;

        replacement = new(text, outcome.WithNotices ?? segment.Source, isTransformed);
        return true;
    }
}