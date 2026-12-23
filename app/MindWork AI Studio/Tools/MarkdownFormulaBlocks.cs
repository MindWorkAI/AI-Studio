using System.Text;

using AIStudio.Chat;

namespace AIStudio.Tools;

/// <summary>
/// Writes the formulas on lines of their own in a way which the reader of an export takes for formulas.
/// </summary>
/// <remarks>
/// Pandoc and Markdig both read \[ as a plain bracket and a block of latex as code. Which blocks are formulas decides
/// MarkdownRenderPlanner, so an export knows the same ones as the chat.
/// </remarks>
internal static class MarkdownFormulaBlocks
{
    private const string MATH_LANGUAGE = "math";
    private const int TAB_WIDTH = 4;

    /// <summary>
    /// From how many columns on Markdown takes indented text for code.
    /// </summary>
    private const int CODE_INDENTATION = 4;

    private static readonly FormulaFence DOLLAR_FENCE = new("$$", "$$");

    /// <summary>
    /// Prepares a text for Pandoc.
    /// </summary>
    /// <remarks>
    /// Pandoc takes a line of a formula between $$ which starts with + or - for a list. A code block of math holds a
    /// formula for it, whatever the lines look like.
    /// </remarks>
    /// <param name="markdown">The text.</param>
    /// <returns>The text with each formula block as a code block of math. Everything else stays as it is.</returns>
    public static string ForPandoc(string markdown) => Rewrite(markdown, static formula =>
    {
        var fence = MarkdownFence.Around([formula]);
        return new(fence + MATH_LANGUAGE, fence);
    });

    /// <summary>
    /// Prepares a text for Markdig, which reads the text of an export into a Word template.
    /// </summary>
    /// <param name="markdown">The text.</param>
    /// <returns>The text with each formula block between $$. Everything else stays as it is.</returns>
    public static string ForMarkdig(string markdown) => Rewrite(markdown, static _ => DOLLAR_FENCE);

    private static string Rewrite(string markdown, Func<string, FormulaFence> fenceOf)
    {
        var plan = MarkdownRenderPlanner.Cut(markdown);
        if (plan.Segments.All(segment => segment.Type is not MarkdownRenderSegmentType.MATH_BLOCK))
            return markdown;

        var prepared = new StringBuilder(markdown.Length);
        var lists = new OpenLists();
        foreach (var segment in plan.Segments)
        {
            var content = segment.GetContent(plan.Source);
            if (segment.Type is MarkdownRenderSegmentType.MATH_BLOCK)
            {
                AppendFormula(prepared, content, fenceOf(content), IndentationOf(plan.Source.AsSpan(segment.FileStart)), lists);
                continue;
            }

            foreach (var line in content.AsSpan().EnumerateLines())
                lists.Read(line);

            prepared.Append(content);
        }

        return prepared.ToString();
    }

    /// <summary>
    /// Writes a formula between the given markers.
    /// </summary>
    /// <remarks>
    /// The block starts where the text of its list item does, so that it stays in the item and the numbers go on after
    /// it. An empty line within the formula would stop LaTeX, so it goes.
    /// </remarks>
    private static void AppendFormula(StringBuilder prepared, string formula, FormulaFence fence, int indentation, OpenLists lists)
    {
        var blockIndentation = lists.ContentColumnAt(indentation);
        prepared.Append(' ', blockIndentation).AppendLineLF(fence.Opening);
        foreach (var line in formula.AsSpan().EnumerateLines())
            if (!line.IsWhiteSpace())
                prepared.Append(' ', blockIndentation + Math.Max(0, IndentationOf(line) - indentation)).Append(line.Trim()).AppendLineLF();

        prepared.Append(' ', blockIndentation).AppendLineLF(fence.Closing);
    }

    /// <summary>
    /// The column at which the text of a line starts.
    /// </summary>
    private static int IndentationOf(ReadOnlySpan<char> line, int startColumn = 0)
    {
        var column = startColumn;
        foreach (var character in line)
        {
            if (character is not ' ' and not '\t')
                break;

            column = character is '\t' ? (column / TAB_WIDTH + 1) * TAB_WIDTH : column + 1;
        }

        return column;
    }

    /// <summary>
    /// The lines around a formula which mark it as one.
    /// </summary>
    private sealed record FormulaFence(string Opening, string Closing);

    /// <summary>
    /// Follows a text line by line and knows the list items which are open at its end.
    /// </summary>
    private sealed class OpenLists
    {
        private readonly Stack<ListItem> items = new();
        private char activeCodeFenceMarker;
        private bool isAfterEmptyLine;

        /// <summary>
        /// Reads the next line of the text.
        /// </summary>
        public void Read(ReadOnlySpan<char> line)
        {
            var text = line.Trim();
            var wasInCode = this.activeCodeFenceMarker is not '\0';
            var isFence = MarkdownRenderPlanner.TryUpdateCodeFenceState(text, ref this.activeCodeFenceMarker);
            if (wasInCode)
                return;

            if (text.IsEmpty)
            {
                this.isAfterEmptyLine = true;
                return;
            }

            //
            // Without an empty line before it, a line of plain text belongs to the item above, no matter where it starts:
            //
            var indentation = IndentationOf(line);
            var item = ListItem.TryRead(text, indentation);
            if (this.isAfterEmptyLine || isFence || item is not null || text[0] is '#' or '>')
                while (this.items.TryPeek(out var open) && indentation < open.ContentColumn)
                    this.items.Pop();

            this.isAfterEmptyLine = false;
            var contentColumn = this.items.TryPeek(out var parent) ? parent.ContentColumn : 0;
            if (item is not null && indentation - contentColumn < CODE_INDENTATION)
                this.items.Push(item);
        }

        /// <summary>
        /// Finds the list item to which a block belongs. The items the block leaves are closed.
        /// </summary>
        /// <param name="indentation">The column at which the block starts. Models often indent it by fewer or more columns than the text of its item.</param>
        /// <returns>The column at which the text of the item starts, or 0 when the block belongs to no item.</returns>
        public int ContentColumnAt(int indentation)
        {
            // Behind the block, no paragraph is open which the next line could belong to:
            this.isAfterEmptyLine = true;
            while (this.items.TryPeek(out var open) && indentation <= open.MarkerColumn)
                this.items.Pop();

            return this.items.TryPeek(out var item) ? item.ContentColumn : 0;
        }
    }

    /// <summary>
    /// An item of a list.
    /// </summary>
    /// <param name="MarkerColumn">The column of its marker, such as - or 1.</param>
    /// <param name="ContentColumn">The column at which its text starts.</param>
    private sealed record ListItem(int MarkerColumn, int ContentColumn)
    {
        private const int MAX_DIGITS = 9;

        /// <summary>
        /// Reads the marker at the start of a line.
        /// </summary>
        /// <param name="text">The line without the white space around it.</param>
        /// <param name="column">The column at which the text starts.</param>
        /// <returns>The item, or null when the line starts none.</returns>
        public static ListItem? TryRead(ReadOnlySpan<char> text, int column)
        {
            var digits = text.IndexOfAnyExceptInRange('0', '9');
            var markerLength = text[0] is '-' or '+' or '*' ? 1 : digits is > 0 and <= MAX_DIGITS && text[digits] is '.' or ')' ? digits + 1 : 0;
            if (markerLength is 0)
                return null;

            var rest = text[markerLength..];
            var markerEnd = column + markerLength;
            if (rest.IsEmpty)
                return new(column, markerEnd + 1);

            var contentColumn = IndentationOf(rest, markerEnd);
            return contentColumn == markerEnd ? null : new(column, contentColumn - markerEnd > CODE_INDENTATION ? markerEnd + 1 : contentColumn);
        }
    }
}