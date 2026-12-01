using Markdig.Extensions.Footnotes;
using Markdig.Syntax;

using Block = Markdig.Syntax.Block;

namespace AIStudio.Tools.Word;

/// <summary>
/// The content of an export into a Word template, split into the blocks at the top level of its Markdown.
/// </summary>
/// <remarks>
/// A model reads the blocks as C1, C2, and so on, and places them into the regions and slots of a template by
/// their numbers, see WordFillPlan; the writer converts the very blocks the model read. The footnotes of the
/// content and the targets of reference links are no blocks of their own: the links carry their targets, and the
/// footnotes follow the text of the last region. Neither are lines across the page, which the writer leaves out
/// anyway, see MarkdownWordConverter, so that the model need not place them.
/// </remarks>
public sealed class WordContent
{
    private WordContent(string markdown, IReadOnlyList<Block> blocks, FootnoteGroup? footnotes)
    {
        this.Markdown = markdown;
        this.Blocks = blocks;
        this.Footnotes = footnotes;
        this.Texts = blocks.Select(block => block.Span.IsEmpty ? string.Empty : markdown.Substring(block.Span.Start, block.Span.Length)).ToList();
    }

    /// <summary>
    /// The whole Markdown text, for an export which does not fill the template.
    /// </summary>
    public string Markdown { get; }

    /// <summary>
    /// The Markdown of each block, in its order, for the model which places them.
    /// </summary>
    public IReadOnlyList<string> Texts { get; }

    /// <summary>
    /// The blocks, in their order.
    /// </summary>
    internal IReadOnlyList<Block> Blocks { get; }

    /// <summary>
    /// The footnotes of the content; null when it has none.
    /// </summary>
    internal FootnoteGroup? Footnotes { get; }

    /// <summary>
    /// Reads a Markdown text with the pipeline the export uses, and splits it into its blocks.
    /// </summary>
    /// <param name="markdown">The Markdown text.</param>
    /// <returns>The content.</returns>
    public static WordContent Of(string markdown)
    {
        var document = MarkdownWordConverter.Parse(markdown);
        var blocks = document.Where(block => block is not (FootnoteGroup or LinkReferenceDefinitionGroup or ThematicBreakBlock)).ToList();
        return new WordContent(markdown, blocks, document.OfType<FootnoteGroup>().FirstOrDefault());
    }
}