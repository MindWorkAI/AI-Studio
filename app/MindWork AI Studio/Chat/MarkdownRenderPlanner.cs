using AIStudio.Chat.Charts;

namespace AIStudio.Chat;

/// <summary>
/// Cuts the text of a message into the parts the chat renders one by one: Markdown, and the formulas
/// between $$ or \[ and \] on lines of their own, or in a code block of latex, tex, or math which holds
/// nothing but a formula, see LatexFormula. The chat also gets the charts of an answer, see ChatChartMarkdown.
/// </summary>
/// <remarks>
/// MudMarkdown shows a formula block as code, so a formula block has to leave the Markdown around it for
/// MathJax. A formula within a line stays in the Markdown, no matter whether MudMarkdown or MathJax
/// sets it, see InlineFormula. Inside a code block, $$ is code, not a formula, and a formula block the
/// model never closed leaves the whole text as Markdown.
/// </remarks>
internal static class MarkdownRenderPlanner
{
    private const string HTML_START_TAG = "<";
    private const string HTML_END_TAG = "</";
    private const string HTML_SELF_CLOSING_TAG = "/>";
    private const string CODE_FENCE_MARKER_BACKTICK = "```";
    private const string CODE_FENCE_MARKER_TILDE = "~~~";
    private const string MATH_BLOCK_MARKER_DOLLAR = "$$";
    private const string MATH_BLOCK_MARKER_BRACKET_OPEN = """\[""";
    private const string MATH_BLOCK_MARKER_BRACKET_CLOSE = """\]""";
    private const string HTML_CODE_FENCE_PREFIX = "```html";

    private static readonly string[] HTML_TAG_MARKERS =
    [
        "<!doctype",
        "<html",
        "<head",
        "<body",
        "<style",
        "<script",
        "<iframe",
        "<svg",
    ];

    /// <summary>
    /// Cuts a text into the parts the chat renders.
    /// </summary>
    /// <param name="text">The text of a message, as stored.</param>
    /// <returns>The plan, or MarkdownRenderPlan.EMPTY when the text shows nothing.</returns>
    public static MarkdownRenderPlan Build(string text)
    {
        var normalized = NormalizeMarkdownForRendering(text);
        return string.IsNullOrWhiteSpace(normalized) ? MarkdownRenderPlan.EMPTY : Cut(normalized, findsCharts: true);
    }

    /// <summary>
    /// Cuts a text into Markdown and the formulas between it, without changing the text beforehand. An
    /// export finds its formulas this way, so that it knows the same ones as the chat, see MarkdownFormulaBlocks.
    /// </summary>
    /// <remarks>
    /// Only the chat shows charts. Everywhere else, the title and the table of a chart are Markdown like any other.
    /// </remarks>
    /// <param name="text">The text.</param>
    /// <returns>The plan. Its parts cover the whole text, except for the markers around the formulas.</returns>
    public static MarkdownRenderPlan Cut(string text) => Cut(text, findsCharts: false);

    private static MarkdownRenderPlan Cut(string text, bool findsCharts)
    {
        var textSpan = text.AsSpan();
        var segments = new List<MarkdownRenderSegment>();
        var activeCodeFenceMarker = '\0';
        var activeMathBlockFenceType = MathBlockFenceType.NONE;
        var markdownSegmentStart = 0;
        var mathContentStart = 0;
        var mathBlockStart = 0;
        var codeFenceStart = 0;
        var codeContentStart = 0;
        var codeFenceLanguage = ReadOnlySpan<char>.Empty;

        for (var lineStart = 0; lineStart < textSpan.Length;)
        {
            var lineEnd = lineStart;
            while (lineEnd < textSpan.Length && textSpan[lineEnd] is not '\r' and not '\n')
                lineEnd++;

            var nextLineStart = lineEnd;
            if (nextLineStart < textSpan.Length)
            {
                if (textSpan[nextLineStart] == '\r')
                    nextLineStart++;

                if (nextLineStart < textSpan.Length && textSpan[nextLineStart] == '\n')
                    nextLineStart++;
            }

            var trimmedLine = TrimWhitespace(textSpan[lineStart..lineEnd]);
            var wasInCodeBlock = activeCodeFenceMarker != '\0';
            if (activeMathBlockFenceType is MathBlockFenceType.NONE && TryUpdateCodeFenceState(trimmedLine, ref activeCodeFenceMarker))
            {
                if (!wasInCodeBlock)
                {
                    codeFenceStart = lineStart;
                    codeContentStart = nextLineStart;
                    codeFenceLanguage = FenceLanguageOf(trimmedLine);
                }
                else if (activeCodeFenceMarker == '\0' && LatexFormula.TryFind(codeFenceLanguage, textSpan[codeContentStart..lineStart], out var formula))
                {
                    var (formulaStart, formulaLength) = formula.GetOffsetAndLength(lineStart - codeContentStart);
                    AddMarkdownSegment(markdownSegmentStart, codeFenceStart);
                    segments.Add(new(MarkdownRenderSegmentType.MATH_BLOCK, codeContentStart + formulaStart, formulaLength, codeFenceStart));
                    markdownSegmentStart = nextLineStart;
                }

                lineStart = nextLineStart;
                continue;
            }

            if (activeCodeFenceMarker != '\0')
            {
                lineStart = nextLineStart;
                continue;
            }

            if (findsCharts
                && activeMathBlockFenceType is MathBlockFenceType.NONE
                && ChatChartMarkdown.TryReadAnchor(trimmedLine, out var chartId)
                && TryFindChartTable(textSpan, nextLineStart, out var tableStart, out var tableEnd, out var afterTable))
            {
                AddMarkdownSegment(markdownSegmentStart, lineStart);
                segments.Add(new(MarkdownRenderSegmentType.CHART, tableStart, tableEnd - tableStart, lineStart, chartId, nextLineStart));
                markdownSegmentStart = afterTable;
                lineStart = afterTable;
                continue;
            }

            if (activeMathBlockFenceType is MathBlockFenceType.NONE)
            {
                if (trimmedLine.SequenceEqual(MATH_BLOCK_MARKER_DOLLAR.AsSpan()))
                {
                    AddMarkdownSegment(markdownSegmentStart, lineStart);
                    mathBlockStart = lineStart;
                    mathContentStart = nextLineStart;
                    activeMathBlockFenceType = MathBlockFenceType.DOLLAR;
                    lineStart = nextLineStart;
                    continue;
                }

                if (trimmedLine.SequenceEqual(MATH_BLOCK_MARKER_BRACKET_OPEN.AsSpan()))
                {
                    AddMarkdownSegment(markdownSegmentStart, lineStart);
                    mathBlockStart = lineStart;
                    mathContentStart = nextLineStart;
                    activeMathBlockFenceType = MathBlockFenceType.BRACKET;
                }
            }
            else if (activeMathBlockFenceType is MathBlockFenceType.DOLLAR && trimmedLine.SequenceEqual(MATH_BLOCK_MARKER_DOLLAR.AsSpan()))
            {
                segments.Add(MathSegment(textSpan, mathContentStart, lineStart, mathBlockStart));

                markdownSegmentStart = nextLineStart;
                activeMathBlockFenceType = MathBlockFenceType.NONE;
            }
            else if (activeMathBlockFenceType is MathBlockFenceType.BRACKET && trimmedLine.SequenceEqual(MATH_BLOCK_MARKER_BRACKET_CLOSE.AsSpan()))
            {
                segments.Add(MathSegment(textSpan, mathContentStart, lineStart, mathBlockStart));

                markdownSegmentStart = nextLineStart;
                activeMathBlockFenceType = MathBlockFenceType.NONE;
            }

            lineStart = nextLineStart;
        }

        if (activeMathBlockFenceType is not MathBlockFenceType.NONE)
            return new(text, [new(MarkdownRenderSegmentType.MARKDOWN, 0, text.Length, 0)]);

        AddMarkdownSegment(markdownSegmentStart, text.Length);
        if (segments.Count == 0)
            segments.Add(new(MarkdownRenderSegmentType.MARKDOWN, 0, text.Length, 0));

        return new(text, segments);

        void AddMarkdownSegment(int start, int end)
        {
            if (end <= start)
                return;

            segments.Add(new(MarkdownRenderSegmentType.MARKDOWN, start, end - start, start));
        }
    }

    private static string NormalizeMarkdownForRendering(string text)
    {
        var textForUser = text.RemoveTextNotMeantForUser();
        var trimmed = TrimWhitespace(textForUser.AsSpan());
        if (trimmed.IsEmpty)
            return string.Empty;

        var cleaned = trimmed.Length == textForUser.Length
            ? textForUser
            : trimmed.ToString();

        if (cleaned.Contains(CODE_FENCE_MARKER_BACKTICK, StringComparison.Ordinal))
            return cleaned;

        if (LooksLikeRawHtml(cleaned))
            return $"{HTML_CODE_FENCE_PREFIX}\n{cleaned}\n{CODE_FENCE_MARKER_BACKTICK}";

        return cleaned;
    }

    private static bool LooksLikeRawHtml(string text)
    {
        var content = text.AsSpan();
        var start = 0;
        while (start < content.Length && char.IsWhiteSpace(content[start]))
            start++;

        content = content[start..];

        // An answer which starts with a chart starts with its anchor, which is an HTML comment, but no HTML:
        var firstLineEnd = content.IndexOfAny('\r', '\n');
        if (ChatChartMarkdown.TryReadAnchor(firstLineEnd < 0 ? content : content[..firstLineEnd], out _))
            return false;

        if (!content.StartsWith(HTML_START_TAG.AsSpan(), StringComparison.Ordinal))
            return false;

        foreach (var marker in HTML_TAG_MARKERS)
            if (content.IndexOf(marker.AsSpan(), StringComparison.OrdinalIgnoreCase) >= 0)
                return true;

        return content.IndexOf(HTML_END_TAG.AsSpan(), StringComparison.Ordinal) >= 0
               || content.IndexOf(HTML_SELF_CLOSING_TAG.AsSpan(), StringComparison.Ordinal) >= 0;
    }

    internal static bool TryUpdateCodeFenceState(ReadOnlySpan<char> trimmedLine, ref char activeCodeFenceMarker)
    {
        var fenceMarker = '\0';
        if (trimmedLine.StartsWith(CODE_FENCE_MARKER_BACKTICK.AsSpan(), StringComparison.Ordinal))
            fenceMarker = '`';
        else if (trimmedLine.StartsWith(CODE_FENCE_MARKER_TILDE.AsSpan(), StringComparison.Ordinal))
            fenceMarker = '~';

        if (fenceMarker == '\0')
            return false;

        activeCodeFenceMarker = activeCodeFenceMarker == '\0'
            ? fenceMarker
            : activeCodeFenceMarker == fenceMarker
                ? '\0'
                : activeCodeFenceMarker;

        return true;
    }

    private static ReadOnlySpan<char> TrimWhitespace(ReadOnlySpan<char> text)
    {
        var start = 0;
        var end = text.Length - 1;

        while (start < text.Length && char.IsWhiteSpace(text[start]))
            start++;

        while (end >= start && char.IsWhiteSpace(text[end]))
            end--;

        return start > end ? ReadOnlySpan<char>.Empty : text[start..(end + 1)];
    }

    /// <summary>
    /// Reads the language behind an opening fence, such as latex in ```latex.
    /// </summary>
    private static ReadOnlySpan<char> FenceLanguageOf(ReadOnlySpan<char> fence)
    {
        var info = TrimWhitespace(fence.TrimStart(fence[0]));
        var end = 0;
        while (end < info.Length && !char.IsWhiteSpace(info[end]))
            end++;

        return info[..end];
    }

    /// <summary>
    /// Finds the table of a chart below its anchor, see ChatChartMarkdown.ToMarkdown: a few lines with the
    /// title, then the rows of the table, each starting with a pipe.
    /// </summary>
    /// <param name="text">The text.</param>
    /// <param name="searchStart">Where the line after the anchor starts.</param>
    /// <param name="tableStart">Where the first row of the table starts.</param>
    /// <param name="tableEnd">Where the last row of the table ends, before its line break.</param>
    /// <param name="afterTable">Where the line after the table starts.</param>
    /// <returns>Whether a table of at least a header and its separator follows the anchor.</returns>
    private static bool TryFindChartTable(ReadOnlySpan<char> text, int searchStart, out int tableStart, out int tableEnd, out int afterTable)
    {
        const int MAX_LINES_BEFORE_TABLE = 3;

        tableStart = -1;
        tableEnd = -1;
        afterTable = -1;
        var linesBeforeTable = 0;
        var tableRows = 0;
        for (var lineStart = searchStart; lineStart < text.Length;)
        {
            var lineEnd = lineStart;
            while (lineEnd < text.Length && text[lineEnd] is not '\r' and not '\n')
                lineEnd++;

            var nextLineStart = lineEnd;
            if (nextLineStart < text.Length && text[nextLineStart] == '\r')
                nextLineStart++;

            if (nextLineStart < text.Length && text[nextLineStart] == '\n')
                nextLineStart++;

            var isTableRow = TrimWhitespace(text[lineStart..lineEnd]).StartsWith('|');
            if (isTableRow)
            {
                if (tableRows == 0)
                    tableStart = lineStart;

                tableRows++;
                tableEnd = lineEnd;
                afterTable = nextLineStart;
            }
            else if (tableRows > 0 || ++linesBeforeTable > MAX_LINES_BEFORE_TABLE)
                break;

            lineStart = nextLineStart;
        }

        return tableRows >= 2;
    }

    /// <summary>
    /// The part of a formula block between its markers, without the line breaks around it.
    /// </summary>
    private static MarkdownRenderSegment MathSegment(ReadOnlySpan<char> text, int start, int end, int blockStart)
    {
        while (start < end && text[start] is '\r' or '\n')
            start++;

        while (end > start && text[end - 1] is '\r' or '\n')
            end--;

        return new(MarkdownRenderSegmentType.MATH_BLOCK, start, end - start, blockStart);
    }

    private enum MathBlockFenceType
    {
        NONE,
        DOLLAR,
        BRACKET,
    }
}