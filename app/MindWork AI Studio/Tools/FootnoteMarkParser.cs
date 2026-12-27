using System.Diagnostics.CodeAnalysis;

using Markdig.Extensions.Footnotes;
using Markdig.Helpers;
using Markdig.Parsers;
using Markdig.Syntax;
using Markdig.Syntax.Inlines;

namespace AIStudio.Tools;

/// <summary>
/// Reads the mark of a footnote, such as "[^1]", before Markdig takes it for a part of a link.
/// </summary>
/// <remarks>
/// Markdig finds a footnote the way it finds a link with a reference, "[text][reference]". So of two footnotes in a row,
/// "[^1][^2]", it takes the first one for the text of a link and drops it, and with it the text in "[text][^1]". Models
/// write several sources in a row all the time.
/// </remarks>
internal sealed class FootnoteMarkParser : InlineParser
{
    public FootnoteMarkParser() => this.OpeningCharacters = ['[', ']'];

    /// <inheritdoc />
    public override bool Match(InlineProcessor processor, ref StringSlice slice) => slice.CurrentChar is '[' ? ReadMark(processor, ref slice) : CloseTextBeforeMark(processor, ref slice);

    private static bool ReadMark(InlineProcessor processor, ref StringSlice slice)
    {
        var start = processor.GetSourcePosition(slice.Start, out var line, out var column);
        if (!TryReadFootnote(processor, ref slice, out var definition) || definition.CreateLinkInline?.Invoke(processor, definition) is not { } link)
            return false;

        link.Span = new SourceSpan(start, processor.GetSourcePosition(slice.Start - 1));
        link.Line = line;
        link.Column = column;
        processor.Inline = link;
        return true;
    }

    /// <summary>
    /// Makes brackets right before the mark of a footnote a part of the text again, since they belong to no link.
    /// </summary>
    private static bool CloseTextBeforeMark(InlineProcessor processor, ref StringSlice slice)
    {
        var behind = slice;
        behind.SkipChar();
        if (processor.Inline?.FirstParentOfType<LinkDelimiterInline>() is not { } opening || !TryReadFootnote(processor, ref behind, out _))
            return false;

        opening.ReplaceBy(new LiteralInline(opening.IsImage ? "![" : "["));
        slice.SkipChar();
        processor.Inline = new LiteralInline("]");
        return true;
    }

    /// <summary>
    /// Reads the mark at the start of a text, and moves the text behind it when the text of the footnote exists.
    /// </summary>
    private static bool TryReadFootnote(InlineProcessor processor, ref StringSlice slice, [NotNullWhen(true)] out FootnoteLinkReferenceDefinition? definition)
    {
        definition = null;
        var behind = slice;
        if (slice.CurrentChar is not '[' || slice.PeekChar() is not '^' || !LinkHelper.TryParseLabel(ref behind, out var label))
            return false;

        if (!processor.Document.TryGetLinkReferenceDefinition(label, out var reference) || reference is not FootnoteLinkReferenceDefinition footnote)
            return false;

        definition = footnote;
        slice = behind;
        return true;
    }
}