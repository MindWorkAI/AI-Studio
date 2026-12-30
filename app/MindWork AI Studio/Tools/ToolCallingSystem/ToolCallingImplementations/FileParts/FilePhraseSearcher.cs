using System.Diagnostics;
using System.Text.Json.Nodes;

using AIStudio.Tools.FileReading;
using AIStudio.Tools.Security;
using AIStudio.Tools.Services;

namespace AIStudio.Tools.ToolCallingSystem.ToolCallingImplementations.FileParts;

/// <summary>
/// Searches a file for words or phrases for a tool: no more hits than fit into the context window, each with the filtered
/// text around it, and where the search goes on.
/// </summary>
/// <remarks>
/// Any tool may search a file this way, as with FilePartReader, and FilePartJson writes the hits into its result. The
/// runtime searches the file in one pass with the readers of that class, see RustService.SearchFileAsync. It compares the
/// phrases with the text as the file holds it, before its prompt injection filter, which makes a search about as fast as
/// reading the file, and filters only the excerpts it returns, each together with the text around it. A call stops after
/// a number of hits or after a time, and names in next where the search goes on. So it keeps no state, and unlike a page
/// of hits, which would have to search the file from its start again, the next call goes on where the last one stopped: a
/// large file with few hits would otherwise take minutes for every page.
/// </remarks>
/// <param name="rustService">Searches the file.</param>
/// <param name="contextWindowRoom">Counts how many hits fit into the context window of the model.</param>
/// <param name="logger">The logger of the tool.</param>
internal sealed class FilePhraseSearcher(RustService rustService, ContextWindowRoom contextWindowRoom, ILogger logger)
{
    /// <summary>
    /// How many hits a call returns at most.
    /// </summary>
    internal const int MAX_HITS = 20;

    /// <summary>
    /// The room below which nothing is searched at all: the result could not hold a single hit.
    /// </summary>
    internal const int LEAST_ROOM_TOKENS = 300;

    /// <summary>
    /// How often the hits are cut and counted again until the result fits into the room.
    /// </summary>
    private const int MAX_FITTING_ATTEMPTS = 5;

    /// <summary>
    /// The share of the hits which a count lets fit that a cut keeps, leaving room for hits longer than their average.
    /// </summary>
    private const int FITTING_PERCENT = 90;

    /// <summary>
    /// How long a call searches before it answers with the hits it found so far. The runtime holds the time itself.
    /// </summary>
    private static readonly TimeSpan SEARCH_TIME = TimeSpan.FromSeconds(60);

    /// <summary>
    /// Searches a part of a file.
    /// </summary>
    /// <remarks>
    /// The whole result counts against the room, as <paramref name="describe"/> writes it. So a tool which puts more into
    /// its result, such as a citation, passes the room as it is.
    /// </remarks>
    /// <param name="context">The call.</param>
    /// <param name="file">The file.</param>
    /// <param name="phrases">The phrases to find, see SearchPhrases.Read.</param>
    /// <param name="request">The part of the file to search.</param>
    /// <param name="room">The room for the result, see ContextWindowRoom.MeasureAsync.</param>
    /// <param name="describe">Writes the result of the tool, see FilePartJson.AddHits. It is called again whenever hits are left out for the room, so it writes a new result each time.</param>
    /// <param name="reportingScope">The action the excerpts are filtered for, which the tool began within that of its call.</param>
    /// <param name="token">The cancellation token.</param>
    /// <returns>What was found, or null when not even one hit fits into the room. Below LEAST_ROOM_TOKENS, nothing is searched.</returns>
    /// <exception cref="ArgumentException">The file has no such part.</exception>
    /// <exception cref="FileUnreadableException">The file cannot be read.</exception>
    public async Task<FoundPhrases?> SearchAsync(ToolExecutionContext context, FileToRead file, IReadOnlyList<string> phrases, FilePartRequest request, MeasuredRoom room, Func<FoundPhrases, JsonObject> describe, PromptInjectionReportingScope reportingScope, CancellationToken token)
    {
        if (room.Tokens < LEAST_ROOM_TOKENS)
            return null;

        var started = Stopwatch.GetTimestamp();
        var search = await rustService.SearchFileAsync(file.Path, phrases, request, MAX_HITS, SEARCH_TIME, reportingScope, file.ReportAs, token);
        if (!search.IsSuccess || search.Response is not { } response)
            throw FilePartFailures.FailureOf(search);

        var facts = file.FactsOf(new FileFacts(response.Format, response.ParsedUnit, response.UnitCount, response.SheetNames ?? []));
        IReadOnlyList<FilePhraseHit> hits = [..response.Hits.Select(hit => new FilePhraseHit(hit.Unit, hit.Sheet, hit.Start, hit.End, hit.Excerpt, hit.PhraseIndexes, hit.ResumeSkipCharacters))];
        IReadOnlyList<FilePartRange> searched = [..response.Searched.Select(range => new FilePartRange(range.Sheet, range.From, range.To))];

        //
        // The first hit beyond those a call returns tells where the next call goes on. The hits which do not fit into the
        // room left in the context window go to the next call as well:
        //
        var keptHits = Math.Min(hits.Count, MAX_HITS);
        var next = keptHits < hits.Count ? ResumeBefore(hits[keptHits], request) : NextOf(response, facts, request);
        var found = new FoundPhrases(facts, SearchedOf(searched, hits, keptHits), [..hits.Take(keptHits)], next, DescribeIssues(facts, response));
        if (room.Tokens is { } roomTokens)
        {
            for (var attempt = 0;; attempt++)
            {
                var text = describe(found).ToJsonString();
                var tokens = await contextWindowRoom.CountAsync(context, text, token);

                // Without a count, a token is taken to hold one character, which it does in the text of most files:
                if (tokens <= roomTokens || (tokens is null && text.Length <= roomTokens))
                    break;

                if (keptHits <= 1 || attempt == MAX_FITTING_ATTEMPTS)
                    return null;

                var fitting = tokens is { } counted ? keptHits * (long)roomTokens * FITTING_PERCENT / (100L * counted) : keptHits / 2;
                keptHits = (int)Math.Clamp(fitting, 1, keptHits - 1);
                found = found with { Searched = SearchedOf(searched, hits, keptHits), Hits = [..hits.Take(keptHits)], Next = ResumeBefore(hits[keptHits], request) };
            }
        }

        logger.LogInformation("A file was searched. ToolCallId={ToolCallId}, Format={Format}, Unit={Unit}, PhraseCount={PhraseCount}, HitCount={HitCount}, ElapsedMilliseconds={ElapsedMilliseconds}, RanOutOfTime={RanOutOfTime}, HasMore={HasMore}", context.ToolCallId, facts.Format, facts.Unit, phrases.Count, found.Hits.Count, (long)Stopwatch.GetElapsedTime(started).TotalMilliseconds, response.RanOutOfTime, found.Next is not null);
        return found;
    }

    /// <summary>
    /// The ranges searched, up to where the next call goes on when it starts in front of a hit which this one leaves out.
    /// </summary>
    /// <param name="searched">The ranges the runtime searched.</param>
    /// <param name="hits">The hits it found.</param>
    /// <param name="keptHits">How many of them the call returns.</param>
    private static IReadOnlyList<FilePartRange> SearchedOf(IReadOnlyList<FilePartRange> searched, IReadOnlyList<FilePhraseHit> hits, int keptHits) => keptHits < hits.Count ? SearchedBefore(searched, hits[keptHits]) : searched;

    /// <summary>
    /// The ranges searched in front of a hit, where a search goes on which stops in front of it, see ResumeBefore. The unit
    /// of the hit counts as searched when the search goes on inside it.
    /// </summary>
    /// <param name="searched">The ranges the runtime searched.</param>
    /// <param name="hit">The first hit which the call leaves out.</param>
    private static IReadOnlyList<FilePartRange> SearchedBefore(IReadOnlyList<FilePartRange> searched, FilePhraseHit hit)
    {
        if (hit.Unit is not { } unit)
            return searched;

        var rangeIndex = searched.ToList().FindLastIndex(range => range.Sheet == hit.Sheet && range.From <= unit && unit <= range.To);
        if (rangeIndex < 0)
            return searched;

        var lastSearched = hit.ResumeSkipCharacters > 0 ? unit : unit - 1;
        var kept = searched.Take(rangeIndex).ToList();
        if (lastSearched >= searched[rangeIndex].From)
            kept.Add(searched[rangeIndex] with { To = lastSearched });

        return kept;
    }

    /// <summary>
    /// The call which goes on in front of a hit, so that it finds that hit again with the text in front of it, but no match
    /// of the hit before.
    /// </summary>
    /// <param name="hit">The first hit which the call leaves out.</param>
    /// <param name="asked">The part of the file the call was asked to search.</param>
    private static FilePartRequest ResumeBefore(FilePhraseHit hit, FilePartRequest asked) => new(hit.Unit, asked.To, asked.Sheet ?? hit.Sheet, hit.ResumeSkipCharacters);

    /// <summary>
    /// The call which goes on behind a search that returned all its hits, or null when it searched to the end of the file.
    /// </summary>
    /// <remarks>
    /// A search which ran out of time goes on where the runtime stopped. A range or a sheet which the model asked for ends
    /// the call, and the next one searches what follows it, as when it reads: the runtime searches a single sheet when a
    /// call names one.
    /// </remarks>
    /// <param name="found">What the runtime found.</param>
    /// <param name="facts">The facts about the file.</param>
    /// <param name="asked">The part of the file the call was asked to search.</param>
    internal static FilePartRequest? NextOf(FileTextSearchResponse found, FileFacts facts, FilePartRequest asked)
    {
        if (found.Resume is { } resume)
            return new FilePartRequest(resume.From, asked.To, asked.Sheet ?? resume.Sheet, resume.SkipCharacters);

        return asked.To is null && asked.Sheet is null ? null : FilePartReader.FollowingPart(facts, found.MoreFollows, asked);
    }

    /// <summary>
    /// What the model learns about a search besides its hits.
    /// </summary>
    private static IReadOnlyList<string> DescribeIssues(FileFacts facts, FileTextSearchResponse found)
    {
        List<string> issues = [];
        if (found.RanOutOfTime)
            issues.Add("The search stopped before the end of the file to answer in time. next searches on where it stopped.");

        if (found.FailedPages.Count > 0)
            issues.Add($"The pages {string.Join(", ", found.FailedPages)} could not be read, so they were not searched.");

        if (found.DetectedFormat is { Length: > 0 })
            issues.Add($"The content of the file does not match its extension. It was read as {facts.Format}.");

        return issues;
    }
}