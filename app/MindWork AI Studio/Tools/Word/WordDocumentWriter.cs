using DocumentFormat.OpenXml;
using DocumentFormat.OpenXml.Packaging;

using W = DocumentFormat.OpenXml.Wordprocessing;

namespace AIStudio.Tools.Word;

/// <summary>
/// Writes Markdown into a copy of a Word template.
/// </summary>
/// <remarks>
/// The document is the template itself, with the text of its body replaced: styles, page layout,
/// headers and footers, and the theme stay exactly as their author made them. The sample text of
/// the template goes along with the rest of the body, so that nothing of it ends up between the
/// content, and so do pages after it, e.g., instructions. A cover page without text stays as it
/// is, together with what follows it up to the text, e.g., a table of contents. Otherwise, the
/// first page keeps the header and footer of the first page of the template, see WordSections,
/// and the text starts where the one of the template does, see WordTemplatePages. When the text
/// runs in other columns there, the first page keeps them as well. The pictures, boxes, and lines
/// of the design around the text stay on their page, see WordShapes, and the text stays clear of
/// those in the footers, see WordFooterClearance.
/// </remarks>
internal static class WordDocumentWriter
{
    /// <summary>
    /// The height of the paragraph which carries the shapes of a page that starts with a table, in twentieths of a point: a single point.
    /// </summary>
    private const int SHAPE_PARAGRAPH_HEIGHT = 20;

    /// <summary>
    /// Writes the Markdown into a copy of the template, which it edits in place.
    /// </summary>
    /// <remarks>
    /// The caller hands over the PackageSkeleton of the template, opened for editing, as WordDocumentFile does: the
    /// template stays untouched, and the SDK saves only XML, never the pictures of the template.
    /// </remarks>
    /// <param name="documentFile">The skeleton of the template, a .docx or a .dotx, positioned at its start; readable, writable, and seekable.</param>
    /// <param name="markdown">The Markdown text to write.</param>
    /// <param name="headingLevels">The heading levels of the Markdown which become the first heading
    /// level of the template, see MarkdownWordConverter.HeadingLevelsOf.</param>
    /// <param name="formulas">The Word formulas of the Markdown; null to leave all of its formulas LaTeX.</param>
    public static void Write(Stream documentFile, string markdown, WordHeadingLevels headingLevels, WordFormulas? formulas = null)
    {
        using var document = WordprocessingDocument.Open(documentFile, true);

        // A template (.dotx) becomes a document; everything else about it stays:
        if (document.DocumentType != WordprocessingDocumentType.Document)
            document.ChangeDocumentType(WordprocessingDocumentType.Document);

        var mainPart = document.MainDocumentPart ?? throw new InvalidDataException("The file contains no Word document.");
        var body = mainPart.Document?.Body ?? throw new InvalidDataException("The file contains no Word document.");

        var numbering = new WordNumbering(mainPart);
        var styles = WordStyles.Of(mainPart);
        var pages = WordTemplatePages.Prepare(body, styles, new WordLayoutEstimate(mainPart.StyleDefinitionsPart?.Styles, numbering));
        var firstPageSection = WordSections.FirstPageSectionOf(body, pages);
        var firstPageSpace = WordSections.MergeSections(body, pages, firstPageSection is not null);
        var sectionProperties = ClearBody(body);

        // A title box of the template takes the heading the answer starts with:
        var answer = MarkdownWordConverter.Parse(markdown);
        var converter = new MarkdownWordConverter(mainPart, styles, numbering, formulas ?? WordFormulas.NONE, headingLevels.HeadingsCarryNumbers);
        var titleBox = WordShapes.TitleBoxOf(pages.FirstPageShapes, styles);
        var title = titleBox is null ? null : converter.TitleOf(answer);
        if (titleBox is not null && title is not null)
            WordShapes.FillTitleBox(titleBox, title, styles);

        // The text runs in the columns of the last section and, when it has its own, of the first page:
        var columnWidths = new[] { sectionProperties, firstPageSection }.OfType<W.SectionProperties>().Select(WordTextArea.NarrowestColumnWidthOf).ToList();
        var content = converter.Convert(answer, TopLevelOf(headingLevels, title is not null), title is not null, columnWidths.Count > 0 ? columnWidths.Min() : null);
        content.InsertRange(0, pages.LeadingEmptyParagraphs);
        if (firstPageSpace > 0)
            content.Insert(0, SpaceOf(firstPageSpace));

        // A cover page stays, with what follows it up to the text, e.g., a table of contents, which Word fills when it opens the document:
        content.InsertRange(0, pages.FrontMatter);
        if (pages.FrontMatter.Any(block => block.Descendants<W.FieldChar>().Any() || block.Descendants<W.SimpleField>().Any()))
            WordSettings.UpdateFieldsOnOpen(mainPart);

        // The estimate knows the styles the content added by now:
        var estimate = new WordLayoutEstimate(mainPart.StyleDefinitionsPart?.Styles, numbering);
        WordFooterClearance.KeepTextClearOfFooters(mainPart, firstPageSection, sectionProperties, pages, estimate);
        if (firstPageSection is not null && sectionProperties is not null)
        {
            var firstPageEnd = WordSections.EndFirstPage(content, firstPageSection, sectionProperties, estimate);
            sectionProperties = firstPageEnd.LastSection;
            PlaceShapes(content, firstPageEnd.NextPageStart, pages.NextPageShapes);
        }

        PlaceShapes(content, 0, pages.FirstPageShapes);
        foreach (var element in content)
            if (sectionProperties is null)
                body.Append(element);
            else
                body.InsertBefore(element, sectionProperties);

        // Only now does the document refer to everything it keeps, e.g., the header of the first page:
        WordPackageCleanup.RemoveWhatOnlyTheBodyUsed(mainPart);
    }

    /// <summary>
    /// Returns the headings of the Markdown which the running heads of the template show once Write wrote it.
    /// </summary>
    /// <remarks>
    /// The placeholders of a template whose body the Markdown replaces are filled before Write runs, see
    /// WordDocumentFile, and its running heads need to know where Write puts the headings: on the levels of the
    /// template, below the title which a title box of the first page takes. This reads the pages from a copy of the
    /// body, since preparing them changes the body, and adds nothing to the document.
    /// </remarks>
    /// <param name="document">The template, opened, before its placeholders are filled.</param>
    /// <param name="markdown">The Markdown text which Write writes afterward.</param>
    /// <param name="headingLevels">The heading levels of the Markdown, as Write takes them.</param>
    /// <returns>The running heads, see WordRunningHeads.</returns>
    public static WordRunningHeads RunningHeadsOf(WordprocessingDocument document, string markdown, WordHeadingLevels headingLevels)
    {
        var mainPart = document.MainDocumentPart ?? throw new InvalidDataException("The file contains no Word document.");
        var body = mainPart.Document?.Body ?? throw new InvalidDataException("The file contains no Word document.");

        var numbering = new WordNumbering(mainPart);
        var styles = WordStyles.Of(mainPart);
        var pages = WordTemplatePages.Prepare((W.Body)body.CloneNode(true), styles, new WordLayoutEstimate(mainPart.StyleDefinitionsPart?.Styles, numbering));
        var answer = MarkdownWordConverter.Parse(markdown);
        var converter = new MarkdownWordConverter(mainPart, styles, numbering, WordFormulas.NONE, headingLevels.HeadingsCarryNumbers);
        var takesTitle = WordShapes.TitleBoxOf(pages.FirstPageShapes, styles) is not null && converter.TitleOf(answer) is not null;
        return converter.RunningHeadsOf(answer, headingLevels, TopLevelOf(headingLevels, takesTitle), takesTitle);
    }

    /// <summary>
    /// Returns the heading level of the Markdown which becomes the first heading level of the template: the one below
    /// the title when a title box takes the heading the Markdown starts with.
    /// </summary>
    private static int TopLevelOf(WordHeadingLevels headingLevels, bool takesTitle) => takesTitle ? headingLevels.TopLevelBelowTitle : headingLevels.TopLevel;

    /// <summary>
    /// Puts the shapes of the design of a page into the first paragraph of the page.
    /// </summary>
    /// <remarks>
    /// The shapes state their positions in relation to the page, so it matters only on which page
    /// their paragraph is. A page which starts with a table gets a paragraph of a single point for them.
    /// </remarks>
    /// <param name="content">The paragraphs and tables of the document.</param>
    /// <param name="pageStart">The index of the first block of the page in the content.</param>
    /// <param name="shapes">The shapes, each in a run of its own, see WordTemplatePages.</param>
    private static void PlaceShapes(List<OpenXmlElement> content, int pageStart, IReadOnlyList<W.Run> shapes)
    {
        if (shapes.Count is 0 || pageStart >= content.Count)
            return;

        if (content[pageStart] is not W.Paragraph paragraph)
            content.Insert(pageStart, paragraph = SpaceOf(SHAPE_PARAGRAPH_HEIGHT));

        OpenXmlElement? previous = paragraph.ParagraphProperties;
        foreach (var shape in shapes)
            previous = previous is null ? paragraph.PrependChild(shape) : paragraph.InsertAfter(shape, previous);
    }

    /// <summary>
    /// An empty paragraph of the given height, which moves the text down.
    /// </summary>
    private static W.Paragraph SpaceOf(int height) => new(new W.ParagraphProperties
    {
        SpacingBetweenLines = new W.SpacingBetweenLines { Before = "0", After = "0", Line = WordNumbers.Write(height), LineRule = W.LineSpacingRuleValues.Exact },
    });

    /// <summary>
    /// Removes everything from the body but the properties of its last section.
    /// </summary>
    /// <remarks>
    /// These properties hold the page size and margins, and they refer to the headers and footers.
    /// The sections before, e.g., a cover page with a header of its own, go with their paragraphs,
    /// once WordSections.MergeSections took over what the document keeps of them.
    /// </remarks>
    /// <param name="body">The body of the document.</param>
    /// <returns>The properties of the last section, before which the content goes; null when the body states none.</returns>
    private static W.SectionProperties? ClearBody(W.Body body)
    {
        var sectionProperties = body.Elements<W.SectionProperties>().LastOrDefault();
        foreach (var element in body.ChildElements.Where(element => element != sectionProperties).ToList())
            element.Remove();

        return sectionProperties;
    }
}