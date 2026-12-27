using AIStudio.Tools.Security;

namespace AIStudio.Tools.DocumentSegments;

/// <summary>
/// The segments of a document after the prompt injection filter: what a model gets, and what becomes of the document
/// with its answers.
/// </summary>
/// <remarks>
/// How one segment is filtered, and how a notice takes the place of a suspicious passage, see FilteredSegment.
/// </remarks>
public sealed class FilteredSegments
{
    /// <summary>
    /// How many texts go through the filter in one request to the runtime.
    /// </summary>
    private const int CHUNK_SIZE = 200;

    private readonly IReadOnlyList<FilteredSegment> segments;
    private readonly string notice;

    /// <summary>
    /// The notice as a segment for the model, or null when it stays as it is.
    /// </summary>
    private readonly DocumentSegment? noticeForModel;

    /// <summary>
    /// Creates the segments of a document from the filtered ones.
    /// </summary>
    /// <param name="segments">The filtered segments, each text once.</param>
    /// <param name="notice">The words which take the place of a suspicious passage, in the language of the app.</param>
    /// <param name="transformsNotice">Whether the model works on the notice as well, because the new texts are in another language than the app may be.</param>
    public FilteredSegments(IReadOnlyList<FilteredSegment> segments, string notice, bool transformsNotice)
    {
        this.segments = segments;
        this.notice = notice;

        var forModel = segments.Select(segment => segment.ForModel).OfType<DocumentSegment>().ToList();

        // Without any other text, the notice is not worth a request:
        if (transformsNotice && forModel.Count > 0 && segments.Any(segment => segment.HasPassages))
        {
            this.noticeForModel = new(new TaggedTextBuilder().Words(notice).Build());
            forModel.Add(this.noticeForModel);
        }

        this.ForModel = forModel;
    }

    /// <summary>
    /// The segments a model gets, in the order of the document. None of them holds a suspicious passage.
    /// </summary>
    public IReadOnlyList<DocumentSegment> ForModel { get; }

    /// <summary>
    /// Passes the words of a document through the prompt injection filter.
    /// </summary>
    /// <param name="segments">The segments to filter, each text once.</param>
    /// <param name="source">The document, as the user reads it in a report.</param>
    /// <param name="notice">The words which take the place of a suspicious passage, in the language of the app.</param>
    /// <param name="transformsNotice">Whether the model works on the notice as well, because the new texts are in another language than the app may be.</param>
    /// <param name="guard">The filter.</param>
    /// <param name="scope">The action the document belongs to.</param>
    public static async Task<FilteredSegments> FilterAsync(IReadOnlyList<DocumentSegment> segments, PromptInjectionSource source, string notice, bool transformsNotice, PromptInjectionGuardService guard, PromptInjectionReportingScope scope)
    {
        var filteredSegments = new List<FilteredSegment>(segments.Count);
        foreach (var chunk in segments.Chunk(CHUNK_SIZE))
        {
            var partsBySegment = await guard.TakeApartAsync(chunk.Select(segment => new PromptInjectionText(FilteredSegment.WordsOf(segment), source)).ToList(), scope);
            for (var index = 0; index < chunk.Length; index++)
                filteredSegments.Add(new(chunk[index], partsBySegment[index]));
        }

        return new(filteredSegments, notice, transformsNotice);
    }

    /// <summary>
    /// Turns the answers of the model into what became of the segments of the document.
    /// </summary>
    /// <param name="outcomes">What became of each segment in ForModel, by its Key.</param>
    public SegmentResults ResultsOf(IReadOnlyDictionary<string, SegmentOutcome> outcomes)
    {
        var finalNotice = this.NoticeOf(outcomes);
        return new(this.segments.ToDictionary(
            segment => segment.Segment.Key,
            segment => segment.OutcomeOf(segment.ForModel is { } sentSegment ? outcomes.GetValueOrDefault(sentSegment.Key, SegmentOutcome.FAILED) : SegmentOutcome.FAILED, finalNotice),
            StringComparer.Ordinal));
    }

    /// <summary>
    /// The notice as the model wrote it, or the one of the app when the model did not deliver a usable one.
    /// </summary>
    private string NoticeOf(IReadOnlyDictionary<string, SegmentOutcome> outcomes)
    {
        if (this.noticeForModel is null || !outcomes.TryGetValue(this.noticeForModel.Key, out var outcome) || outcome is not { Status: SegmentStatus.TRANSFORMED, Text: { } text })
            return this.notice;

        return TaggedText.ContainsTagLikeText(text) ? this.notice : TextSegmentWriter.InOneLine(text).Trim();
    }
}