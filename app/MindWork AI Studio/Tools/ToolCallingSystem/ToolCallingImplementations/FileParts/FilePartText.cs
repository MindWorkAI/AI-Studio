using System.Globalization;
using System.Text;

using AIStudio.Tools.FileReading;

namespace AIStudio.Tools.ToolCallingSystem.ToolCallingImplementations.FileParts;

/// <summary>
/// Writes the content of a part of a file as the model reads it in the result of a tool, and keeps a part within a
/// number of characters.
/// </summary>
/// <remarks>
/// Lines and rows stand in a code fence, each with its number and a colon in front, so that the model can name every one
/// of them and read on at it. The fence is longer than every run of backticks in the content, so that no content closes
/// it. Each sheet of a workbook gets a heading with its name, and each page or slide one with its number, as an attached
/// document in the chat does, see ContentStreamSseHandler. A unit which goes on behind characters that an earlier part
/// held is marked as continued. A file without units, such as a web page, comes as it is, and so do the lines of flowing
/// text, see FileFacts.IsProse.
/// </remarks>
internal static class FilePartText
{
    /// <summary>
    /// The share of what fits which a cut keeps at least to end behind a line break or a space instead of inside a word.
    /// </summary>
    private const int LEAST_PERCENT_KEPT_BY_A_CUT_AT_A_BREAK = 50;

    /// <summary>
    /// Writes the content of a part.
    /// </summary>
    /// <param name="facts">The facts about the file, with the unit of the part.</param>
    /// <param name="segments">The segments of the part, in order.</param>
    /// <param name="request">The part as it was asked for, for the unit which goes on behind skipped characters.</param>
    /// <returns>The content for the model.</returns>
    public static string Write(FileFacts facts, IReadOnlyList<FilePartSegment> segments, FilePartRequest request)
    {
        if (segments.Count == 0)
            return string.Empty;

        return facts.Unit switch
        {
            FileReadUnit.LINE when facts.IsProse => WriteProse(segments),
            FileReadUnit.LINE => WriteNumbered(facts, segments, request, facts.Format is "csv" or "tsv" ? facts.Format : string.Empty),
            FileReadUnit.ROW => WriteSheets(facts, segments, request),
            FileReadUnit.PAGE or FileReadUnit.ESTIMATED_PAGE or FileReadUnit.SLIDE => WriteSections(facts, segments, request),
            _ => string.Concat(segments.Select(segment => segment.Content))
        };
    }

    /// <summary>
    /// Splits the content of a part into the ranges of units it holds, each with its text as Write puts it.
    /// </summary>
    /// <remarks>
    /// The first line which came along in front of the part counts to no range, since the model did not ask for it, but
    /// its text belongs to the first section, where the model read it. Joined, the texts hold what Write gives for the
    /// whole part, apart from the space between the sheets of a workbook.
    /// </remarks>
    /// <param name="facts">The facts about the file, with the unit of the part.</param>
    /// <param name="segments">The segments of the part, in order.</param>
    /// <param name="request">The part as it was asked for, for the first line and the unit which goes on behind skipped characters.</param>
    /// <returns>One section per sheet of a workbook, one for any other file, one without a range for a file without units, and none for a part without content.</returns>
    public static IReadOnlyList<FilePartSection> SectionsOf(FileFacts facts, IReadOnlyList<FilePartSegment> segments, FilePartRequest request)
    {
        if (segments.Count == 0)
            return [];

        if (!facts.Unit.HasUnits)
            return [new FilePartSection(null, Write(facts, segments, request))];

        var sections = new List<FilePartSection>();
        var written = 0;
        var start = CountFirstLine(segments, request);
        while (start < segments.Count)
        {
            var sheet = segments[start].SheetName;
            var end = start + 1;
            while (end < segments.Count && segments[end].SheetName == sheet)
                end++;

            var units = segments.Skip(start).Take(end - start).Select(segment => segment.Unit).OfType<int>().ToList();
            if (units.Count > 0)
            {
                sections.Add(new FilePartSection(new FilePartRange(sheet, units[0], units[^1]), Write(facts, [..segments.Skip(written).Take(end - written)], request)));
                written = end;
            }

            start = end;
        }

        return sections;
    }

    /// <summary>
    /// Keeps as much of a part as fits into a number of characters, as the model reads it, and finds where the rest goes on.
    /// </summary>
    /// <remarks>
    /// The part keeps whole units as far as they fit, so that the next part starts at a unit. Only when not even the
    /// first unit fits, it is cut, behind a line break or a space where that keeps enough of it, and the next part
    /// starts inside it. The first line which came along in front of the part stays while it fits, since it usually
    /// names the columns.<br/><br/>
    /// The rows of a workbook keep the formulas behind them, and those of the other rows come with the rest. Only when a
    /// single row fits, but not together with its formulas, they are left out, and the part notes it: otherwise, no part
    /// would ever get past that row.
    /// </remarks>
    /// <param name="facts">The facts about the file, with the unit of the part.</param>
    /// <param name="segments">The segments of the part, in order.</param>
    /// <param name="request">The part as it was asked for.</param>
    /// <param name="maxCharacters">How many characters the content and the formulas may take together, as Write and FilePartFormulas put them.</param>
    /// <param name="formulas">The formulas behind the rows of the part, or null when it has none.</param>
    /// <returns>What was kept, and the request for the rest.</returns>
    public static KeptFilePart KeepWithin(FileFacts facts, IReadOnlyList<FilePartSegment> segments, FilePartRequest request, int maxCharacters, FileFormulas? formulas = null)
    {
        if (LengthOf(segments, formulas) <= maxCharacters)
            return new KeptFilePart(segments, null, false, formulas);

        // Formulas alone, whose cells the file holds without any results, cannot be cut:
        if (segments.Count == 0)
            return new KeptFilePart(segments, null, false);

        //
        // The most whole segments which fit, found by halving: writing them takes as long as they are, and a part holds
        // up to some thousand lines:
        //
        var fitting = 0;
        var tooMany = segments.Count;
        while (tooMany - fitting > 1)
        {
            var middle = fitting + (tooMany - fitting) / 2;
            if (LengthOf([..segments.Take(middle)], FormulasInFrontOf(middle)) <= maxCharacters)
                fitting = middle;
            else
                tooMany = middle;
        }

        var firstLineCount = CountFirstLine(segments, request);
        if (fitting > firstLineCount)
            return new KeptFilePart([..segments.Take(fitting)], RestFrom(facts, segments, fitting, 0, request), false, FormulasInFrontOf(fitting));

        // The first line which came along does not fit even alone, so the part is kept without it:
        if (fitting < firstLineCount)
            return KeepWithin(facts, [..segments.Skip(firstLineCount)], request, maxCharacters, formulas?.From(request.From ?? 1)) with { LeftOutFirstLine = true };

        // Not even the first unit of the part fits besides the first line, so that unit is cut:
        List<FilePartSegment> kept = [..segments.Take(firstLineCount)];
        var first = segments[firstLineCount];
        var keptFormulas = FormulasInFrontOf(firstLineCount);
        var room = maxCharacters - LengthOf([..kept, first with { Content = string.Empty }], keptFormulas);
        var keptCharacters = room > 0 ? CutIndex(first.Content, room) : 0;

        // A run of backticks in what is kept lengthens the fence around it:
        while (keptCharacters > 0 && LengthOf([..kept, first with { Content = first.Content[..keptCharacters] }], keptFormulas) > maxCharacters)
            keptCharacters = CutIndex(first.Content, keptCharacters - 1);

        if (keptCharacters > 0)
            kept.Add(first with { Content = first.Content[..keptCharacters] });

        // The row fits, and only its formulas do not:
        if (keptCharacters == first.Content.Length && first.Unit is { } row && keptFormulas is not null)
        {
            var rest = firstLineCount + 1 < segments.Count ? RestFrom(facts, segments, firstLineCount + 1, 0, request) : null;
            return new KeptFilePart(kept, rest, false, keptFormulas.WithIncompleteRow(first.SheetName, row));
        }

        return new KeptFilePart(kept, RestFrom(facts, segments, firstLineCount, keptCharacters, request), false, keptFormulas);

        int LengthOf(IReadOnlyList<FilePartSegment> measured, FileFormulas? measuredFormulas) => Write(facts, measured, request).Length + FilePartFormulas.Write(measuredFormulas).Length;

        // Only the segments of a workbook, which all have a row, come with formulas:
        FileFormulas? FormulasInFrontOf(int index) => segments[index].Unit is { } unit ? formulas?.InFrontOf(facts.SheetNames, segments[index].SheetName, unit) : formulas;
    }

    /// <summary>
    /// Whether segments hold any characters of the part itself, besides the first line which came along in front of it.
    /// </summary>
    /// <param name="segments">The segments of the part, in order.</param>
    /// <param name="request">The part as it was asked for.</param>
    public static bool HoldsBody(IReadOnlyList<FilePartSegment> segments, FilePartRequest request) =>
        segments.Skip(CountFirstLine(segments, request)).Any(segment => segment.Content.Length > 0);

    /// <summary>
    /// How many segments in front of a part are the first line of the file, which came along with it: one or none.
    /// </summary>
    private static int CountFirstLine(IReadOnlyList<FilePartSegment> segments, FilePartRequest request) =>
        request.WithFirstLine && segments.Count > 0 && segments[0].Unit < (request.From ?? 1) ? 1 : 0;

    /// <summary>
    /// The request which reads on at a segment, behind the characters of it which were kept.
    /// </summary>
    /// <param name="facts">The facts about the file.</param>
    /// <param name="segments">The segments of the part, in order.</param>
    /// <param name="index">The segment which was not kept whole.</param>
    /// <param name="keptCharacters">How many characters of that segment were kept.</param>
    /// <param name="request">The part as it was asked for.</param>
    private static FilePartRequest RestFrom(FileFacts facts, IReadOnlyList<FilePartSegment> segments, int index, int keptCharacters, FilePartRequest request)
    {
        var segment = segments[index];

        // A file without units goes on behind every character kept:
        if (segment.Unit is not { } unit)
            return request with { SkipCharacters = request.SkipCharacters + segments.Take(index).Sum(kept => kept.Content.Length) + keptCharacters };

        // A request which names its sheet reads only that one, whose name the facts may spell in another normalization:
        return request.ContinuedAt(unit, request.Sheet ?? segment.SheetName, keptCharacters, facts.SheetNames.FirstOrDefault());
    }

    /// <summary>
    /// Where a text is cut to keep at most a number of its UTF-16 code units: behind the last line break among them, or
    /// else behind the last space, as long as either keeps enough of them, and otherwise right there. A character which
    /// takes two code units, such as an emoji, is never split.
    /// </summary>
    /// <param name="text">The text.</param>
    /// <param name="maxLength">How many code units of it may be kept.</param>
    /// <returns>How many code units are kept.</returns>
    public static int CutIndex(string text, int maxLength)
    {
        if (text.Length <= maxLength)
            return text.Length;

        var limit = char.IsLowSurrogate(text[maxLength]) ? maxLength - 1 : maxLength;
        if (limit <= 0)
            return 0;

        var leastKept = limit * LEAST_PERCENT_KEPT_BY_A_CUT_AT_A_BREAK / 100;
        var lineBreak = text.LastIndexOf('\n', limit - 1, limit);
        if (lineBreak >= 0 && lineBreak + 1 >= leastKept)
            return lineBreak + 1;

        for (var index = limit - 1; index >= leastKept && index > 0; index--)
            if (char.IsWhiteSpace(text[index]))
                return index + 1;

        return limit;
    }

    /// <summary>
    /// Whether a segment is the unit the part started in behind characters which an earlier part held.
    /// </summary>
    private static bool IsContinued(FileFacts facts, FilePartSegment segment, FilePartRequest request) =>
        request.SkipCharacters > 0
        && segment.Unit == (request.From ?? 1)
        && (request.Sheet is not null || segment.SheetName == facts.SheetNames.FirstOrDefault());

    /// <summary>
    /// The sheets of a workbook, each with a heading and its rows.
    /// </summary>
    private static string WriteSheets(FileFacts facts, IReadOnlyList<FilePartSegment> segments, FilePartRequest request)
    {
        var text = new StringBuilder();
        var start = 0;
        while (start < segments.Count)
        {
            var sheet = segments[start].SheetName;
            var end = start + 1;
            while (end < segments.Count && segments[end].SheetName == sheet)
                end++;

            if (text.Length > 0)
                text.Append("\n\n");

            if (sheet is not null)
                text.Append("## Sheet '").Append(sheet).Append("'\n\n");

            text.Append(WriteNumbered(facts, [..segments.Skip(start).Take(end - start)], request, "csv"));
            start = end;
        }

        return text.ToString();
    }

    /// <summary>
    /// Lines or rows in a code fence, each with its number.
    /// </summary>
    private static string WriteNumbered(FileFacts facts, IReadOnlyList<FilePartSegment> segments, FilePartRequest request, string language)
    {
        var fence = MarkdownFence.Around(segments.Select(segment => segment.Content));
        var text = new StringBuilder();
        text.Append(fence).AppendLineLF(language);
        foreach (var segment in segments)
        {
            if (segment.Unit is { } unit)
                text.Append(unit.ToString(CultureInfo.InvariantCulture)).Append(IsContinued(facts, segment, request) ? " (continued): " : ": ");

            text.AppendLineLF(segment.Content);
        }

        return text.Append(fence).ToString();
    }

    /// <summary>
    /// The lines of flowing text, without their numbers.
    /// </summary>
    /// <remarks>
    /// The segments leave out blank lines, see RustService.ReadFilePartAsync, but in Markdown, a blank line ends a paragraph
    /// or a table. So one stands wherever the numbers of two lines tell that lines are missing between them.
    /// </remarks>
    private static string WriteProse(IReadOnlyList<FilePartSegment> segments)
    {
        var text = new StringBuilder();
        for (var index = 0; index < segments.Count; index++)
        {
            if (index > 0)
                text.Append(segments[index].Unit - segments[index - 1].Unit > 1 ? "\n\n" : "\n");

            text.Append(segments[index].Content);
        }

        return text.ToString();
    }

    /// <summary>
    /// Pages or slides, each with a heading.
    /// </summary>
    private static string WriteSections(FileFacts facts, IReadOnlyList<FilePartSegment> segments, FilePartRequest request)
    {
        var name = facts.Unit is FileReadUnit.SLIDE ? "Slide" : "Page";
        var text = new StringBuilder();
        foreach (var segment in segments)
        {
            if (text.Length > 0)
                text.Append("\n\n");

            if (segment.Unit is { } unit)
            {
                List<string> marks = [];
                if (facts.Unit is FileReadUnit.ESTIMATED_PAGE)
                    marks.Add("estimated");

                if (IsContinued(facts, segment, request))
                    marks.Add("continued");

                text.Append("## ").Append(name).Append(' ').Append(unit.ToString(CultureInfo.InvariantCulture));
                if (marks.Count > 0)
                    text.Append(" (").Append(string.Join(", ", marks)).Append(')');

                text.Append("\n\n");
            }

            text.Append(segment.Content.TrimEnd('\n', '\r'));
        }

        return text.ToString();
    }
}