using AIStudio.Tools.Services;

using Markdig.Extensions.Footnotes;
using Markdig.Extensions.Mathematics;
using Markdig.Syntax;

using Block = Markdig.Syntax.Block;

namespace AIStudio.Tools.Word;

/// <summary>
/// The content of an export into a Word template, split into the blocks at the top level of its Markdown.
/// </summary>
/// <remarks>
/// A model reads the blocks as C1, C2, and so on, and places them into the regions and slots of a template by
/// their numbers, see WordFillPlan; the writer converts the very blocks the model read, and reads those the model
/// wrote anew with ParseWritten. The footnotes of the
/// content and the targets of reference links are no blocks of their own: the links carry their targets, and the
/// footnotes follow the text of the last region. Neither are lines across the page, which the writer leaves out
/// anyway, see MarkdownWordConverter, so that the model need not place them.
///
/// The notice that AI generated the content, when it is switched on, is no block either: the model would place it
/// or leave it out like any other. The writer puts it after the content instead, before its footnotes, see
/// WordTemplateFiller, and an export which does not fill the template writes it as the end of the whole text.
/// </remarks>
public sealed class WordContent
{
    /// <summary>
    /// The footnotes of the content, by their labels as Markdig reads them.
    /// </summary>
    private readonly Dictionary<string, Footnote> footnotesByLabel;

    /// <summary>
    /// The Markdown of the footnotes and of the targets of reference links, which Markdown a model writes for the
    /// template refers to; empty when the content has neither.
    /// </summary>
    private readonly string definitions;

    private WordContent(string markdown, MarkdownDocument document, string disclosure)
    {
        this.Markdown = AIGeneratedContentDisclosureService.AppendDisclosure(markdown, disclosure);
        this.Disclosure = disclosure.Length is 0 ? [] : BlocksOf(MarkdownWordConverter.Parse(disclosure));
        this.Blocks = BlocksOf(document);
        this.Footnotes = document.OfType<FootnoteGroup>().FirstOrDefault();
        this.Texts = this.Blocks.Select(block => TextOf(markdown, block)).ToList();

        var footnotes = this.Footnotes?.OfType<Footnote>().ToList() ?? [];
        this.footnotesByLabel = footnotes.Where(footnote => footnote.Label is not null).GroupBy(footnote => footnote.Label!, StringComparer.Ordinal).ToDictionary(group => group.Key, group => group.First(), StringComparer.Ordinal);

        // Markdig keeps each footnote as the target of a link as well. A footnote needs only its label here, since
        // the written Markdown refers to the footnote of the content, whose text follows the content anyway:
        var targets = document.Descendants<LinkReferenceDefinition>().Where(definition => definition is not FootnoteLinkReferenceDefinition).Select(definition => TextOf(markdown, definition));
        var footnoteLabels = this.footnotesByLabel.Keys.Select(label => $"[{(label.StartsWith('^') ? label : $"^{label}")}]: .");
        this.definitions = string.Join("\n\n", targets.Concat(footnoteLabels).Where(text => text.Length > 0));
    }

    /// <summary>
    /// The whole Markdown text, followed by the notice that AI generated it, for an export which does not fill the template.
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
    /// The blocks of the notice that AI generated the content, which end the content in a filled template; empty without the notice.
    /// </summary>
    internal IReadOnlyList<Block> Disclosure { get; }

    /// <summary>
    /// Reads a Markdown text with the pipeline the export uses, and splits it into its blocks.
    /// </summary>
    /// <param name="markdown">The Markdown text, without the notice that AI generated it.</param>
    /// <param name="disclosure">The notice that AI generated the text, see AIGeneratedContentDisclosureService.DisclosureOf; empty for none.</param>
    /// <returns>The content.</returns>
    public static WordContent Of(string markdown, string disclosure = "")
    {
        // The model reads the formulas the way they are read here, so its blocks have to come from the same text:
        var prepared = MarkdownFormulaBlocks.ForMarkdig(markdown);
        return new(prepared, MarkdownWordConverter.ParsePrepared(prepared), disclosure);
    }

    /// <summary>
    /// Reads Markdown which a model wrote for the template, e.g., a cell of aligned columns, so that its footnotes and
    /// reference links refer to those of the content.
    /// </summary>
    /// <remarks>
    /// Markdown knows a footnote or the target of a reference link only within the same text, so the definitions of
    /// the content follow the Markdown while it is read. A footnote then shows the number it has in the content, since
    /// the footnotes of the content follow its text, see WordTemplateFiller. A footnote which the content lacks stays
    /// as text, e.g., [^9].
    /// </remarks>
    /// <param name="markdown">The Markdown the model wrote.</param>
    /// <returns>The blocks at the top level, without footnotes, targets of links, and lines across the page.</returns>
    internal IReadOnlyList<Block> ParseWritten(string markdown)
    {
        var document = MarkdownWordConverter.Parse(this.definitions.Length is 0 ? markdown : $"{markdown}\n\n{this.definitions}");
        foreach (var link in document.Descendants<FootnoteLink>())
            if (!link.IsBackLink && link.Footnote.Label is { } label && this.footnotesByLabel.TryGetValue(label, out var footnote))
                link.Footnote = footnote;

        return BlocksOf(document);
    }

    /// <summary>
    /// Returns every formula which an export of the content may write, each once.
    /// </summary>
    /// <param name="plan">What goes where in the template, with what the AI task wrote; null without a plan.</param>
    internal IReadOnlyCollection<WordFormula> FormulasOf(WordFillPlan? plan)
    {
        var cells = plan?.Regions.Values.SelectMany(region => region.Rows ?? []).SelectMany(row => row).Select(cell => cell.Markdown) ?? [];
        var written = cells.Concat(plan?.Rewritten ?? []).SelectMany(this.ParseWritten);
        IEnumerable<Block> footnotes = this.Footnotes is null ? [] : [this.Footnotes];
        return this.Blocks.Concat(this.Disclosure).Concat(footnotes).Concat(written).SelectMany(FormulasWithin).Where(formula => formula.Latex.Length > 0).Distinct().ToList();
    }

    /// <summary>
    /// Returns how a block of the content begins, as a reader reads it, e.g., to tell the user about a block which a
    /// filled template lacks.
    /// </summary>
    /// <param name="index">The index of the block.</param>
    /// <param name="maxLength">How many characters the beginning has at most, an ellipsis included.</param>
    /// <returns>The beginning on one line, without the Markdown which decorates it; empty for a block without text.</returns>
    internal string BeginningOf(int index, int maxLength) => WordOutlineText.Shorten(ReadableTextOf(this.Blocks[index]), maxLength) ?? string.Empty;

    /// <summary>
    /// Returns the blocks at the top level of a document, without footnotes, targets of links, and lines across the page.
    /// </summary>
    private static List<Block> BlocksOf(MarkdownDocument document) => document.Where(block => block is not (FootnoteGroup or LinkReferenceDefinitionGroup or ThematicBreakBlock)).ToList();

    private static IEnumerable<WordFormula> FormulasWithin(Block block)
    {
        // Of a single paragraph or heading, Markdig names only what lies within its line when it is asked for that:
        var elements = block is LeafBlock { Inline: { } inline } ? inline.Descendants() : block.Descendants().Prepend(block);
        foreach (var element in elements)
            switch (element)
            {
                case MathBlock math:
                    yield return WordFormula.Of(math);
                    break;

                case MathInline math:
                    yield return WordFormula.Of(math);
                    break;
            }
    }

    private static string TextOf(string markdown, Block block) => block.Span.IsEmpty ? string.Empty : markdown.Substring(block.Span.Start, block.Span.Length);

    /// <summary>
    /// Reads the text of a block as a reader reads it, with a line for each block within it, e.g., each item of a list.
    /// </summary>
    private static string ReadableTextOf(Block block) => block switch
    {
        ContainerBlock container => string.Join('\n', container.Select(ReadableTextOf)),
        LeafBlock { Inline: not null } leaf => PlainFileExport.ToPlainText(leaf),
        LeafBlock leaf => leaf.Lines.ToString(),

        _ => string.Empty,
    };
}