using AIStudio.Tools.OpenXml;

using DocumentFormat.OpenXml;
using DocumentFormat.OpenXml.Packaging;

using Markdig.Extensions.Footnotes;
using Markdig.Extensions.Mathematics;
using Markdig.Extensions.Tables;
using Markdig.Syntax;
using Markdig.Syntax.Inlines;

using M = DocumentFormat.OpenXml.Math;
using W = DocumentFormat.OpenXml.Wordprocessing;

namespace AIStudio.Tools.Word;

/// <summary>
/// Converts Markdown into the paragraphs and tables of a Word document.
/// </summary>
/// <remarks>
/// Markdig reads the Markdown with the pipeline AI Studio uses everywhere else, so the document
/// holds what the chat shows. Every paragraph takes its look from the styles of the template; only
/// what Markdown itself marks, such as the alignment of a column, is formatted directly. This class
/// goes through the blocks; what a block holds within its lines goes to MarkdownWordInlines, and
/// lists and tables go to MarkdownWordLists and MarkdownWordTables.
///
/// A formula becomes a Word formula when WordFormulas knows it, and stays LaTeX otherwise. The footnotes
/// have no counterpart which a template could style, so they follow the text as a list, with their
/// numbers raised, rather than going to the foot of the page.
///
/// A line across the page, which models like to put between the parts of an answer, stays out: a
/// template divides its text by its headings and sections, and a line of its own would only stand in
/// the way of its design.
/// </remarks>
/// <param name="mainPart">The main part of the document, which keeps the targets of the links.</param>
/// <param name="styles">The styles of the template.</param>
/// <param name="numbering">The numbering of the lists.</param>
/// <param name="formulas">The Word formulas of the text.</param>
/// <param name="headingsCarryNumbers">Whether the answer numbers its headings itself, see WordHeadingLevels; a heading
/// whose style the template numbers leaves its own number out then.</param>
internal sealed class MarkdownWordConverter(MainDocumentPart mainPart, WordStyles styles, WordNumbering numbering, WordFormulas formulas, bool headingsCarryNumbers)
{
    /// <summary>
    /// The thickness of the line above the footnotes, in eighths of a point: three quarters of a point, as Word draws it.
    /// </summary>
    private const uint THEMATIC_BREAK_SIZE = 6;

    /// <summary>
    /// The space between that line and the text, in points.
    /// </summary>
    private const uint THEMATIC_BREAK_SPACE = 1;

    private readonly MarkdownWordInlines inlines = new(styles, formulas, uri => mainPart.AddHyperlinkRelationship(uri, true).Id);
    private readonly MarkdownWordLists lists = new(styles, numbering);
    private readonly MarkdownWordTables tables = new(styles);

    /// <summary>
    /// How many levels each heading moves up, so that the top level of the answer becomes the first
    /// heading level of the template.
    /// </summary>
    private int headingShift;

    /// <summary>
    /// The width in which the converted blocks run, e.g., a narrow column of a template, in twentieths of a point;
    /// null when it is unknown. Lists move in by a part of it at most, see MarkdownWordLists.
    /// </summary>
    public int? TextWidth { get; private set; }

    /// <summary>
    /// Reads a Markdown text with the pipeline AI Studio uses everywhere else, with all the formulas the chat shows,
    /// see MarkdownFormulaBlocks.
    /// </summary>
    /// <param name="markdown">The Markdown text.</param>
    /// <returns>The blocks of the text. Their positions refer to the prepared text; see ParsePrepared for a caller which needs them.</returns>
    public static MarkdownDocument Parse(string markdown) => ParsePrepared(MarkdownFormulaBlocks.ForMarkdig(markdown));

    /// <summary>
    /// Reads a Markdown text whose formulas MarkdownFormulaBlocks prepared already.
    /// </summary>
    /// <param name="markdown">The prepared Markdown text.</param>
    /// <returns>The blocks of the text, with their positions in it.</returns>
    public static MarkdownDocument ParsePrepared(string markdown) => Markdig.Markdown.Parse(markdown, Markdown.READING_MARKDOWN_PIPELINE);

    /// <summary>
    /// Returns the levels of the headings in a Markdown text which become the first heading level of a template.
    /// </summary>
    /// <param name="markdown">The Markdown text, e.g., the answer without the sources AI Studio adds below it.</param>
    /// <returns>The top level of all headings, the one of those after the heading the text starts with, and whether
    /// the text numbers its headings itself.</returns>
    public static WordHeadingLevels HeadingLevelsOf(string markdown)
    {
        var document = Parse(markdown);
        var headings = document.Descendants<HeadingBlock>().ToList();
        if (headings.Count is 0)
            return WordHeadingLevels.AS_THEY_ARE;

        var topLevel = headings.Min(heading => heading.Level);
        var headingsBelowTitle = document.FirstOrDefault() is HeadingBlock title ? headings.Where(heading => heading != title).ToList() : headings;
        return new(topLevel, headingsBelowTitle.Count is 0 ? topLevel : headingsBelowTitle.Min(heading => heading.Level), WordHeadingNumbers.AreNumbered(headings));
    }

    /// <summary>
    /// Returns the text of the heading a Markdown text starts with, which becomes the title of the document.
    /// </summary>
    /// <remarks>
    /// The document gains nothing by this: a link in the heading adds no target to it.
    /// </remarks>
    /// <param name="document">The blocks of the Markdown text, see Parse.</param>
    /// <returns>The text of the heading, as the document shows it; null when the Markdown text starts with no heading.</returns>
    public string? TitleOf(MarkdownDocument document)
    {
        if (document.FirstOrDefault() is not HeadingBlock heading)
            return null;

        var title = this.UnlinkedParagraphOf(heading).InnerText;
        return string.IsNullOrWhiteSpace(title) ? null : title;
    }

    /// <summary>
    /// Returns the headings of a Markdown text which the running heads of a template show, as Convert writes them.
    /// </summary>
    /// <remarks>
    /// Like TitleOf, this adds nothing to the document, so that it may run before the text is written, e.g., while
    /// the placeholders of a template are filled ahead of the text, see WordDocumentWriter.RunningHeadsOf.
    /// </remarks>
    /// <param name="document">The blocks of the Markdown text, see Parse.</param>
    /// <param name="headingLevels">The heading levels of the Markdown text.</param>
    /// <param name="topHeadingLevel">The heading level which becomes the first heading level of the template, as Convert takes it.</param>
    /// <param name="skipsTitle">Whether the heading the text starts with stays out, since it became the title, see TitleOf.</param>
    /// <returns>The running heads, see WordRunningHeads.</returns>
    public WordRunningHeads RunningHeadsOf(MarkdownDocument document, WordHeadingLevels headingLevels, int topHeadingLevel, bool skipsTitle)
    {
        var shift = Math.Max(0, topHeadingLevel - 1);
        var chapterLevel = Math.Max(1, headingLevels.TopLevelBelowTitle - topHeadingLevel + 1);
        var title = skipsTitle ? document.FirstOrDefault() as HeadingBlock : null;
        var headings = document.Descendants<HeadingBlock>().Where(heading => heading != title).ToList();
        return new WordRunningHeads(chapterLevel, this.FirstHeadingOf(headings, chapterLevel, shift), this.FirstHeadingOf(headings, chapterLevel + 1, shift));
    }

    /// <summary>
    /// Returns the text of the first heading which Convert writes on a heading level of the template.
    /// </summary>
    /// <returns>The text, as the document shows it; null when no heading with text lands on that level.</returns>
    private string? FirstHeadingOf(List<HeadingBlock> headings, int level, int shift) => headings
        .Where(heading => Math.Max(1, heading.Level - shift) == level)
        .Select(heading => this.HeadingTextOf(heading, level))
        .FirstOrDefault(text => text is not null);

    /// <summary>
    /// Returns the text of a heading on a heading level of the template, without the number the style of that level shows.
    /// </summary>
    private string? HeadingTextOf(HeadingBlock heading, int level)
    {
        var paragraph = this.UnlinkedParagraphOf(heading);
        if (headingsCarryNumbers && styles.FindHeading(level) is { } styleId && this.ShowsNumbers(styleId))
            WordHeadingNumbers.RemoveLeadingNumber(paragraph);

        var text = paragraph.InnerText.Trim();
        return text.Length > 0 ? text : null;
    }

    /// <summary>
    /// Converts what a heading holds into a paragraph whose links add no target to the document, for a place which
    /// takes its text only. So its formulas stay LaTeX.
    /// </summary>
    private W.Paragraph UnlinkedParagraphOf(HeadingBlock heading) => new MarkdownWordInlines(styles, WordFormulas.NONE, _ => string.Empty).ParagraphOf(heading.Inline, null);

    /// <summary>
    /// Converts the blocks of a Markdown text.
    /// </summary>
    /// <param name="document">The blocks of the Markdown text, see Parse.</param>
    /// <param name="topHeadingLevel">The heading level which becomes the first heading level of the template,
    /// see WordHeadingLevels. A heading above it becomes one of the first level as well.</param>
    /// <param name="skipsTitle">Whether the heading the text starts with stays out, since it became the title, see TitleOf.</param>
    /// <param name="textWidth">The width in which the text runs, e.g., the narrowest column of its sections, in
    /// twentieths of a point; null when it is unknown.</param>
    /// <returns>The paragraphs and tables, in the order the document lists them. The last one is a paragraph.</returns>
    /// <remarks>
    /// When the default style of the template leaves no space after a paragraph, an empty paragraph
    /// separates the blocks, the way such a template separates its own text. Lists, quotations, and
    /// tables count as one block each, and a heading brings its own space along.
    /// </remarks>
    public List<OpenXmlElement> Convert(MarkdownDocument document, int topHeadingLevel, bool skipsTitle, int? textWidth) => this.Convert(skipsTitle ? document.Skip(1).ToList() : document.ToList(), topHeadingLevel, textWidth);

    /// <summary>
    /// Converts blocks of a Markdown text into paragraphs and tables, e.g., those which fill a region of a template.
    /// </summary>
    /// <param name="blocks">The blocks at the top level of the text, in their order.</param>
    /// <param name="topHeadingLevel">The heading level which becomes the first heading level of the template,
    /// see WordHeadingLevels. A heading above it becomes one of the first level as well.</param>
    /// <param name="textWidth">The width in which the text runs, e.g., a column, a cell, or a text box, in
    /// twentieths of a point; null when it is unknown.</param>
    /// <returns>The paragraphs and tables, in the order the document lists them. The last one is a paragraph.</returns>
    public List<OpenXmlElement> Convert(IReadOnlyList<Markdig.Syntax.Block> blocks, int topHeadingLevel, int? textWidth)
    {
        this.headingShift = Math.Max(0, topHeadingLevel - 1);
        this.TextWidth = textWidth;
        var elements = new List<OpenXmlElement>();
        W.Paragraph? lastSeparator = null;
        foreach (var block in blocks)
        {
            var elementsBefore = elements.Count;
            this.AddBlock(block, elements);
            if (styles.LeavesNoSpaceAfterParagraphs && block is not HeadingBlock && elements.Count > elementsBefore)
                elements.Add(lastSeparator = new W.Paragraph());
        }

        // Nothing follows the last block to separate it from:
        if (lastSeparator is not null && elements[^1] == lastSeparator)
            elements.RemoveAt(elements.Count - 1);

        EndWithParagraph(elements);
        return elements;
    }

    /// <summary>
    /// Adds a block of the Markdown to the document.
    /// </summary>
    /// <param name="block">The block.</param>
    /// <param name="elements">The paragraphs and tables of the document so far.</param>
    /// <param name="paragraphStyleId">The style of a plain paragraph within the block, e.g., of a quotation; null for the default style.</param>
    public void AddBlock(Markdig.Syntax.Block block, List<OpenXmlElement> elements, string? paragraphStyleId = null)
    {
        switch (block)
        {
            case HeadingBlock heading:
                var headingStyleId = styles.HeadingOf(Math.Max(1, heading.Level - this.headingShift));
                var headingParagraph = this.ParagraphOf(heading.Inline, headingStyleId);
                if (headingsCarryNumbers && this.ShowsNumbers(headingStyleId))
                {
                    WordHeadingNumbers.RemoveLeadingNumber(headingParagraph);
                    MarkdownWordInlines.KeepLoneFormulaInText(headingParagraph);
                }

                elements.Add(headingParagraph);
                break;

            // A template divides its text by its headings and sections, not by lines:
            case ThematicBreakBlock:
                break;

            // The targets of reference links, which the links carry already:
            case LinkReferenceDefinitionGroup or LinkReferenceDefinition:
                break;

            case MathBlock math:
                elements.Add(this.ParagraphOf(math, paragraphStyleId));
                break;

            case CodeBlock code:
                elements.Add(ParagraphOfLines(LinesOf(code), styles.CodeBlock));
                break;

            case LeafBlock { Inline: { } inline }:
                elements.Add(this.ParagraphOf(inline, paragraphStyleId));
                break;

            // A block whose text Markdig keeps as it is stays as written:
            case LeafBlock leaf:
                elements.Add(ParagraphOfLines(LinesOf(leaf), paragraphStyleId));
                break;

            case ListBlock list:
                this.lists.Add(list, elements, 0, this);
                break;

            case QuoteBlock quote:
                foreach (var child in quote)
                    this.AddBlock(child, elements, styles.Quote);

                break;

            case Table table:
                // Word joins two tables in a row into one:
                if (elements.LastOrDefault() is W.Table)
                    elements.Add(new W.Paragraph());

                elements.Add(this.tables.TableOf(table, this));
                break;

            case FootnoteGroup footnotes:
                this.AddFootnotes(footnotes, elements);
                break;

            case ContainerBlock container:
                foreach (var child in container)
                    this.AddBlock(child, elements, paragraphStyleId);

                break;
        }
    }

    /// <summary>
    /// Converts what a block holds within its lines into a paragraph, see MarkdownWordInlines.
    /// </summary>
    /// <param name="content">What the block holds; null for an empty paragraph.</param>
    /// <param name="styleId">The ID of the paragraph style; null for the default style.</param>
    /// <returns>The paragraph.</returns>
    public W.Paragraph ParagraphOf(ContainerInline? content, string? styleId) => this.inlines.ParagraphOf(content, styleId);

    /// <summary>
    /// Converts a formula on lines of its own into a paragraph: a Word formula, or its LaTeX as the model wrote it.
    /// </summary>
    /// <param name="math">The formula.</param>
    /// <param name="styleId">The ID of the paragraph style; null for the default style.</param>
    /// <returns>The paragraph.</returns>
    public W.Paragraph ParagraphOf(MathBlock math, string? styleId)
    {
        if (!formulas.TryGet(WordFormula.Of(math), out var wordFormula))
        {
            var fence = new string(math.FencedChar, math.OpeningFencedCharCount);
            return ParagraphOfLines([fence, ..LinesOf(math), fence], styleId);
        }

        // Without a justification of its own, the formula stands where the template wants its formulas:
        var paragraph = MarkdownWordInlines.ParagraphWithStyle(styleId);
        paragraph.Append(new M.Paragraph(wordFormula));
        return paragraph;
    }

    /// <summary>
    /// Determines whether the template numbers the paragraphs of a style, e.g., of its chapters.
    /// </summary>
    private bool ShowsNumbers(string styleId) => styles.ShownNumberingOf(styleId) is { } shown && shown.NumberingId?.Val?.Value is { } instance && numbering.ShowsNumber(instance, shown.NumberingLevelReference?.Val?.Value ?? 0);

    /// <summary>
    /// Adds an empty paragraph when the content ends with something else, i.e., with a table, or
    /// when there is no content at all. Word wants a body and a table cell to end with a paragraph,
    /// and offers to repair a file which does not.
    /// </summary>
    /// <param name="elements">The paragraphs and tables of the body or of a table cell.</param>
    public static void EndWithParagraph(List<OpenXmlElement> elements)
    {
        if (elements.LastOrDefault() is not W.Paragraph)
            elements.Add(new W.Paragraph());
    }

    /// <summary>
    /// One paragraph for lines which have to stay as they are, such as code: each line starts on
    /// a new line of the paragraph, and spaces and tabs stay as well.
    /// </summary>
    private static W.Paragraph ParagraphOfLines(IEnumerable<string> lines, string? styleId)
    {
        var paragraph = MarkdownWordInlines.ParagraphWithStyle(styleId);
        var isFirstLine = true;
        foreach (var line in lines)
        {
            if (!isFirstLine)
                paragraph.Append(new W.Run(new W.Break()));

            var run = new W.Run();
            var pieces = OpenXmlText.XmlSafe(line).Split('\t');
            for (var index = 0; index < pieces.Length; index++)
            {
                if (index > 0)
                    run.Append(new W.TabChar());

                if (pieces[index].Length > 0)
                    run.Append(new W.Text(pieces[index]) { Space = SpaceProcessingModeValues.Preserve });
            }

            paragraph.Append(run);
            isFirstLine = false;
        }

        return paragraph;
    }

    /// <summary>
    /// Adds the footnotes below a line, each starting with its raised number, the way the chat shows them.
    /// </summary>
    private void AddFootnotes(FootnoteGroup footnotes, List<OpenXmlElement> elements)
    {
        elements.Add(ThematicBreak());
        foreach (var footnote in footnotes.OfType<Footnote>())
        {
            var note = new List<OpenXmlElement>();
            foreach (var block in footnote)
                this.AddBlock(block, note);

            if (note.FirstOrDefault() is not W.Paragraph firstParagraph)
                note.Insert(0, firstParagraph = new W.Paragraph());

            MarkdownWordInlines.KeepFirstFormulaInText(firstParagraph);
            var number = MarkdownWordInlines.RaisedNumberOf(footnote.Order);
            var space = MarkdownWordInlines.PlainRunOf(" ");
            if (firstParagraph.ParagraphProperties is { } properties)
                properties.InsertAfterSelf(number).InsertAfterSelf(space);
            else
                firstParagraph.PrependChild(space).InsertBeforeSelf(number);

            elements.AddRange(note);
        }
    }

    /// <summary>
    /// A line across the page above the footnotes, the way Word draws one: as the lower border of an empty paragraph.
    /// </summary>
    private static W.Paragraph ThematicBreak() => new(new W.ParagraphProperties
    {
        ParagraphBorders = new W.ParagraphBorders
        {
            BottomBorder = new W.BottomBorder { Val = W.BorderValues.Single, Size = THEMATIC_BREAK_SIZE, Space = THEMATIC_BREAK_SPACE, Color = "auto" },
        },
    });

    private static IEnumerable<string> LinesOf(LeafBlock leaf)
    {
        for (var index = 0; index < leaf.Lines.Count; index++)
            yield return leaf.Lines.Lines[index].Slice.ToString();
    }
}