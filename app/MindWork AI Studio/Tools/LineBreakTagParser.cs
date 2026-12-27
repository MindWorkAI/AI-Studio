using System.Text.RegularExpressions;

using Markdig.Helpers;
using Markdig.Parsers;
using Markdig.Syntax;

namespace AIStudio.Tools;

/// <summary>
/// Reads the HTML tag of a line break in each of its spellings: "&lt;br&gt;", "&lt;br/&gt;", "&lt;br /&gt;", and "&lt;/br&gt;".
/// </summary>
internal sealed partial class LineBreakTagParser : InlineParser
{
    public LineBreakTagParser() => this.OpeningCharacters = ['<'];

    /// <inheritdoc />
    public override bool Match(InlineProcessor processor, ref StringSlice slice)
    {
        var length = 0;
        foreach (var match in Tag().EnumerateMatches(slice.AsSpan()))
            length = match.Length;

        if (length is 0)
            return false;

        var start = processor.GetSourcePosition(slice.Start, out var line, out var column);
        processor.Inline = new LineBreakTagInline
        {
            Span = new SourceSpan(start, start + length - 1),
            Line = line,
            Column = column,
        };

        slice.Start += length;
        return true;
    }

    [GeneratedRegex(@"\A</?br[ \t]*/?>", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex Tag();
}