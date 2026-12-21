using AIStudio.Tools.FileReading;

namespace AIStudio.Tools.ToolCallingSystem.ToolCallingImplementations.Files;

/// <summary>
/// Searches the parts of a file one after the other and collects the hits, each with the text around it.
/// </summary>
/// <remarks>
/// Each segment of a part is one unit, such as a line or a page, and a phrase is found only within it, see
/// FileTextMatching. A unit too long for one part goes on in the next one, behind the characters which arrived already,
/// see RustService.ReadFilePartAsync; the end of such a unit is kept and searched again together with the rest of it, so
/// that a phrase across the cut is found, and a match found before is not counted twice. Matches close together share one
/// hit and its excerpt, as long as the excerpt stays short. The collector stops at the first hit beyond the number it
/// keeps, so that the search goes on right there, see ResumeBefore.
/// </remarks>
/// <param name="facts">The facts about the file, from its first part.</param>
/// <param name="normalizedPhrases">The phrases to find, see FileTextMatching.NormalizePhrase.</param>
/// <param name="maxHits">How many hits a call returns at most.</param>
internal sealed class FileSearchCollector(FileFacts facts, IReadOnlyList<string> normalizedPhrases, int maxHits)
{
    /// <summary>
    /// How many characters an excerpt shows before the first and behind the last match of its hit.
    /// </summary>
    internal const int CONTEXT_CHARACTERS = 150;

    /// <summary>
    /// How long an excerpt may grow by matches close together, and how long a line or row may be to be shown whole.
    /// </summary>
    internal const int MAX_EXCERPT_CHARACTERS = 1_000;

    /// <summary>
    /// How many characters of a unit cut between two parts are searched again with its rest: more than the longest phrase
    /// takes, even with a few line breaks between its words.
    /// </summary>
    internal const int OVERLAP_CHARACTERS = 1_000;

    /// <summary>
    /// How far an excerpt may move its edge to start or end at a space instead of inside a word.
    /// </summary>
    private const int SNAP_CHARACTERS = 30;

    private readonly List<SearchInFileHit> hits = [];
    private readonly List<FilePartRange> searched = [];
    private UnitTail? tail;

    /// <summary>
    /// The hits in the order of the file, one more than a call returns once IsFull.
    /// </summary>
    public IReadOnlyList<SearchInFileHit> Hits => this.hits;

    /// <summary>
    /// Whether the collector found the first hit beyond those a call returns, and searched no further.
    /// </summary>
    public bool IsFull => this.hits.Count > maxHits;

    /// <summary>
    /// The ranges of units searched, one per sheet of a workbook, in the order of the file.
    /// </summary>
    public IReadOnlyList<FilePartRange> Searched => this.searched;

    /// <summary>
    /// Searches the next part of the file.
    /// </summary>
    /// <param name="segments">The segments of the part, in order.</param>
    /// <param name="request">The part as it was asked for.</param>
    /// <param name="restOfPart">The request for the rest of the part, when it stopped at its character limit.</param>
    public void Add(IReadOnlyList<FilePartSegment> segments, FilePartRequest request, FilePartRequest? restOfPart)
    {
        string? lastText = null;
        var lastOffset = 0;
        for (var index = 0; index < segments.Count && !this.IsFull; index++)
        {
            var segment = segments[index];
            var offset = index == 0 && this.StartsInside(segment, request) ? request.SkipCharacters : 0;
            var text = segment.Content;
            var searchedBefore = 0;
            if (this.tail is { } unitTail && unitTail.Unit == segment.Unit && unitTail.Sheet == segment.SheetName && unitTail.End == offset)
            {
                text = unitTail.Text + text;
                offset -= unitTail.Text.Length;
                searchedBefore = unitTail.Text.Length;
            }

            this.tail = null;
            this.RecordSearched(segment);

            // The last unit of a part which stopped inside it goes on in the next part:
            var goesOn = index == segments.Count - 1 && restOfPart is { SkipCharacters: > 0 } && segment.Unit == restOfPart.From;
            this.Search(segment, text, offset, searchedBefore, goesOn);
            lastText = text;
            lastOffset = offset;
        }

        // A part which stopped inside its last unit goes on with that unit, whose end is searched again with the rest:
        if (!this.IsFull && lastText is not null && restOfPart is { SkipCharacters: > 0 } && segments[^1].Unit == restOfPart.From)
        {
            var start = Math.Max(0, lastText.Length - OVERLAP_CHARACTERS);
            if (start > 0 && char.IsLowSurrogate(lastText[start]))
                start++;

            this.tail = new UnitTail(segments[^1].Unit, segments[^1].SheetName, lastOffset + lastText.Length, lastText[start..]);
        }
    }

    /// <summary>
    /// The request which goes on in front of a hit, so that it finds that hit again with the text in front of it, but no
    /// match of the hit before.
    /// </summary>
    /// <param name="index">The hit, at least the second.</param>
    /// <param name="asked">The part of the file the call was asked to search.</param>
    public FilePartRequest ResumeBefore(int index, FilePartRequest asked)
    {
        var hit = this.hits[index];
        return new FilePartRequest(hit.Unit, asked.To, asked.Sheet ?? hit.Sheet, this.SkipBefore(index));
    }

    /// <summary>
    /// The request which goes on where a search stopped before the next part, such as at the end of its time.
    /// </summary>
    /// <remarks>
    /// A part which stopped inside a unit goes on a little earlier, behind the last match found there, so that a phrase
    /// across the cut is found.
    /// </remarks>
    /// <param name="following">The request for the next part.</param>
    public FilePartRequest ResumeAt(FilePartRequest following)
    {
        if (this.tail is not { } unitTail || following.From != unitTail.Unit || following.SkipCharacters != unitTail.End)
            return following;

        var skip = unitTail.End - unitTail.Text.Length;
        if (this.hits is [.., var last] && last.Unit == unitTail.Unit && last.Sheet == unitTail.Sheet)
            skip = Math.Max(skip, last.End);

        return following with { SkipCharacters = skip };
    }

    /// <summary>
    /// The ranges searched in front of a hit, where a search goes on which stops in front of it, see ResumeBefore. The unit
    /// of the hit counts as searched when the search goes on inside it.
    /// </summary>
    /// <param name="index">The hit, at least the second.</param>
    public IReadOnlyList<FilePartRange> SearchedBefore(int index)
    {
        if (this.hits[index] is not { Unit: { } unit } hit)
            return this.searched;

        var rangeIndex = this.searched.FindLastIndex(range => range.Sheet == hit.Sheet && range.From <= unit && unit <= range.To);
        if (rangeIndex < 0)
            return this.searched;

        var lastSearched = this.SkipBefore(index) > 0 ? unit : unit - 1;
        var kept = this.searched.Take(rangeIndex).ToList();
        if (lastSearched >= this.searched[rangeIndex].From)
            kept.Add(this.searched[rangeIndex] with { To = lastSearched });

        return kept;
    }

    /// <summary>
    /// How many characters of the unit of a hit a search skips which goes on in front of it: up to the start of its
    /// excerpt, but past every match of the hit before in the same unit.
    /// </summary>
    private int SkipBefore(int index)
    {
        var hit = this.hits[index];
        var previous = this.hits[index - 1];
        return previous.Unit == hit.Unit && previous.Sheet == hit.Sheet ? Math.Max(hit.Start, previous.End) : hit.Start;
    }

    /// <summary>
    /// Whether a segment is the unit the part started in behind characters which an earlier part held.
    /// </summary>
    private bool StartsInside(FilePartSegment segment, FilePartRequest request) =>
        request.SkipCharacters > 0
        && (segment.Unit is null || (segment.Unit == (request.From ?? 1) && (request.Sheet is not null || segment.SheetName == facts.SheetNames.FirstOrDefault())));

    private void RecordSearched(FilePartSegment segment)
    {
        if (segment.Unit is not { } unit)
            return;

        if (this.searched.Count > 0 && this.searched[^1].Sheet == segment.SheetName)
            this.searched[^1] = this.searched[^1] with { To = unit };
        else
            this.searched.Add(new FilePartRange(segment.SheetName, unit, unit));
    }

    /// <summary>
    /// Finds the phrases in the text of a unit and adds its hits.
    /// </summary>
    /// <param name="segment">The segment the text belongs to.</param>
    /// <param name="text">The text, perhaps with the end of the unit from the part before in front of it.</param>
    /// <param name="offset">Where the text starts in its unit, or in the file without units.</param>
    /// <param name="searchedBefore">How many characters at the start of the text were searched before.</param>
    /// <param name="goesOn">Whether the unit goes on behind the text, in the next part.</param>
    private void Search(FilePartSegment segment, string text, int offset, int searchedBefore, bool goesOn)
    {
        var showsWholeUnit = facts.Unit is FileReadUnit.LINE or FileReadUnit.ROW && offset == 0 && !goesOn && text.Length <= MAX_EXCERPT_CHARACTERS;
        OpenHit? open = null;
        foreach (var match in FileTextMatching.Find(text, normalizedPhrases))
        {
            // A match the part before found already:
            if (match.End <= searchedBefore)
                continue;

            var windowStart = showsWholeUnit ? 0 : Math.Max(0, match.Start - CONTEXT_CHARACTERS);
            var windowEnd = showsWholeUnit ? text.Length : Math.Min(text.Length, match.End + CONTEXT_CHARACTERS);
            if (open is not null && windowStart <= open.WindowEnd && Math.Max(windowEnd, open.WindowEnd) - open.WindowStart <= MAX_EXCERPT_CHARACTERS)
            {
                open.WindowEnd = Math.Max(open.WindowEnd, windowEnd);
                open.MatchEnd = Math.Max(open.MatchEnd, match.End);
                open.PhraseIndexes.Add(match.PhraseIndex);
                continue;
            }

            if (open is not null)
                this.hits.Add(Close(open, segment, text, offset, goesOn));

            open = new OpenHit(windowStart, windowEnd, match.Start, match.End, [match.PhraseIndex]);

            // The first hit beyond those a call returns is only there to tell where the next call goes on:
            if (this.hits.Count == maxHits)
                break;
        }

        if (open is not null)
            this.hits.Add(Close(open, segment, text, offset, goesOn));
    }

    /// <summary>
    /// Writes a hit with its excerpt, which starts and ends at a space where one lies close to its edge.
    /// </summary>
    private static SearchInFileHit Close(OpenHit open, FilePartSegment segment, string text, int offset, bool goesOn)
    {
        var start = open.WindowStart;
        if (start > 0)
        {
            for (var index = start; index < Math.Min(start + SNAP_CHARACTERS, open.MatchStart); index++)
            {
                if (!char.IsWhiteSpace(text[index]))
                    continue;

                start = index + 1;
                break;
            }

            if (start < text.Length && char.IsLowSurrogate(text[start]))
                start++;
        }

        var end = open.WindowEnd;
        if (end < text.Length)
        {
            for (var index = end - 1; index >= Math.Max(end - SNAP_CHARACTERS, open.MatchEnd); index--)
            {
                if (!char.IsWhiteSpace(text[index]))
                    continue;

                end = index;
                break;
            }

            if (end > 0 && char.IsHighSurrogate(text[end - 1]))
                end--;
        }

        var excerpt = text[start..end].Trim();
        if (offset + start > 0)
            excerpt = $"…{excerpt}";

        if (end < text.Length || goesOn)
            excerpt = $"{excerpt}…";

        return new SearchInFileHit(segment.Unit, segment.SheetName, offset + start, offset + open.MatchEnd, excerpt, [..open.PhraseIndexes.Distinct().Order()]);
    }

    /// <summary>
    /// A hit whose excerpt may still grow by the next match.
    /// </summary>
    private sealed class OpenHit(int windowStart, int windowEnd, int matchStart, int matchEnd, List<int> phraseIndexes)
    {
        public int WindowStart { get; } = windowStart;

        public int WindowEnd { get; set; } = windowEnd;

        public int MatchStart { get; } = matchStart;

        public int MatchEnd { get; set; } = matchEnd;

        public List<int> PhraseIndexes { get; } = phraseIndexes;
    }

    /// <summary>
    /// The end of a unit which the next part goes on with.
    /// </summary>
    /// <param name="Unit">The unit, or null in a file without units.</param>
    /// <param name="Sheet">The sheet of a row, as the segment names it.</param>
    /// <param name="End">Where the text ends in its unit, which is where the next part starts.</param>
    /// <param name="Text">The last characters of the unit.</param>
    private sealed record UnitTail(int? Unit, string? Sheet, int End, string Text);
}