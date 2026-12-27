using System.Text;

namespace AIStudio.Tools;

/// <summary>
/// Writes tables as Markdown.
/// </summary>
/// <remarks>
/// A cell is Markdown itself and has to stay on one line, so no text goes into a cell as it is: EscapeCell
/// takes text which may carry Markdown, and CodeCell takes text from somewhere else, such as a web page.
/// </remarks>
public static class MarkdownTable
{
    /// <summary>
    /// Appends a table, each of its rows on a line of its own.
    /// </summary>
    /// <param name="markdown">What to append the table to. It has to end with a line break.</param>
    /// <param name="headers">The cells of the header, one for each column.</param>
    /// <param name="rows">The cells of each row, in the order of the columns.</param>
    public static void Append(StringBuilder markdown, IReadOnlyList<string> headers, IEnumerable<IReadOnlyList<string>> rows)
    {
        AppendRow(markdown, headers);
        AppendRow(markdown, headers.Select(_ => "---"));
        foreach (var row in rows)
            AppendRow(markdown, row);
    }

    private static void AppendRow(StringBuilder markdown, IEnumerable<string> cells)
    {
        markdown.Append('|');
        foreach (var cell in cells)
        {
            markdown.Append(' ');
            if (cell.Length > 0)
                markdown.Append(cell).Append(' ');

            markdown.Append('|');
        }

        markdown.AppendLineLF();
    }

    /// <summary>
    /// Makes a text fit into a cell. Other Markdown in it, such as bold words, keeps its meaning.
    /// </summary>
    public static string EscapeCell(string text) => ToSingleLine(text)
        .Replace("\\", "\\\\", StringComparison.Ordinal)
        .Replace("|", "\\|", StringComparison.Ordinal);

    /// <summary>
    /// Shows a text literally in a cell, as code.
    /// </summary>
    /// <remarks>
    /// For what somebody else wrote: HTML stays visible instead of vanishing, a link cannot be clicked, and
    /// a name after an at sign notifies nobody once the table is posted, e.g., into an issue. The pipe is
    /// escaped here as well: a table splits its cells before it looks for code.
    /// </remarks>
    public static string CodeCell(string text)
    {
        var code = ToSingleLine(text).Replace("|", "\\|", StringComparison.Ordinal);
        if (code.Length is 0)
            return string.Empty;

        // Next to the fence, a backtick would belong to it. Markdown takes one space on each side away again:
        var fence = MarkdownFence.AroundInline(code);
        var padding = code.StartsWith('`') || code.EndsWith('`') ? " " : string.Empty;
        return $"{fence}{padding}{code}{padding}{fence}";
    }

    private static string ToSingleLine(string text) => text.ReplaceLineEndings(" ").Trim();
}