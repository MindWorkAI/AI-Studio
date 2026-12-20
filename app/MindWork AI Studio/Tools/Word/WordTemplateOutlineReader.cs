using AIStudio.Tools.TemplatePlaceholders;

using DocumentFormat.OpenXml;
using DocumentFormat.OpenXml.Packaging;

using W = DocumentFormat.OpenXml.Wordprocessing;

namespace AIStudio.Tools.Word;

/// <summary>
/// Reads the outline of a Word template: the places an export may fill, the blocks of its body, and its sections.
/// </summary>
/// <remarks>
/// The reader walks the template the same way each time, the body first, then the headers and footers in the order of
/// the sections which show them, so that the same file always gives the same IDs. It changes nothing, so it reads a
/// template opened for reading as well as one opened for editing, before anything changed. Nothing here knows a
/// particular template: what a place is follows from how the file marks it, and which label belongs to a value from
/// where both lie on the page.
/// </remarks>
internal sealed partial class WordTemplateOutlineReader
{
    /// <summary>
    /// The pages of the first page: the body up to its first page break, and the header and footer it shows.
    /// </summary>
    public const string FIRST_PAGE = "first page";

    /// <summary>
    /// The type of a slot of a placeholder whose name the catalog does not know, e.g., because of a typing error.
    /// </summary>
    public const string PLACEHOLDER_TYPE_UNKNOWN = "unknown";

    /// <summary>
    /// The type of a slot of a placeholder which the runs of its paragraph do not hold as plain text, e.g., one across a link.
    /// </summary>
    public const string PLACEHOLDER_TYPE_UNSUPPORTED = "unsupported";

    /// <summary>
    /// The pages of the body after the first one.
    /// </summary>
    private const string LATER_PAGES = "later pages";

    /// <summary>
    /// How many blocks of the body the outline lists at most, so that it fits into the context of small models.
    /// </summary>
    /// <remarks>
    /// The slots keep the IDs of their blocks behind them, too. A template with more blocks gets no analysis, see
    /// DocumentTemplateAnalysisIssue.TEMPLATE_TOO_LONG.
    /// </remarks>
    internal const int MAX_BLOCKS = 400;

    private const int MAX_SAMPLE_LENGTH = 120;

    private const int MAX_PREVIEW_LENGTH = 80;

    private const int MAX_LABEL_LENGTH = 60;

    /// <summary>
    /// How long the text of a paragraph slot, e.g., a subject line, may be at most.
    /// </summary>
    private const int MAX_PARAGRAPH_SLOT_LENGTH = 200;

    /// <summary>
    /// How long the text of a cell which labels the cell right of it may be at most.
    /// </summary>
    private const int MAX_CELL_LABEL_LENGTH = 40;

    /// <summary>
    /// How many columns a table of labels and values has at most; a wider table holds data rather than a form.
    /// </summary>
    private const int MAX_FORM_TABLE_COLUMNS = 4;

    /// <summary>
    /// How many rows of a table the outline shows at most: enough to tell a header from samples and a row which
    /// hints at further ones.
    /// </summary>
    private const int MAX_TABLE_ROWS = 6;

    /// <summary>
    /// How many rows at the end of a longer table the outline shows besides: enough for the rows which stay below the
    /// entries, e.g., the net sum, the tax, and the gross sum of an invoice.
    /// </summary>
    private const int MAX_TABLE_LAST_ROWS = 3;

    /// <summary>
    /// How much of the text of a cell the outline shows at most: enough for a sample of a sentence or two, from which
    /// a model tells what a column takes.
    /// </summary>
    private const int MAX_TABLE_CELL_LENGTH = 120;

    /// <summary>
    /// How many paragraphs a bookmark around whole paragraphs may cover.
    /// </summary>
    private const int MAX_BOOKMARK_PARAGRAPHS = 20;

    private readonly MainDocumentPart mainPart;
    private readonly Dictionary<string, W.Style> paragraphStyles = new(StringComparer.Ordinal);
    private readonly string? defaultParagraphStyleId;
    private readonly HashSet<string> bookmarkNames = new(StringComparer.OrdinalIgnoreCase);
    private readonly HashSet<string> formFieldNames = new(StringComparer.OrdinalIgnoreCase);
    private readonly List<WordPendingSlot> slots = [];
    private readonly List<PlaceholderIssue> lookalikes = [];
    private readonly List<WordOutlineLabel> labels = [];
    private readonly List<WordFrameGroup> frames = [];
    private readonly Dictionary<string, List<WordField>> references = new(StringComparer.OrdinalIgnoreCase);
    private readonly HashSet<W.Paragraph> coveredParagraphs = [];
    private readonly Dictionary<int, HashSet<OpenXmlPart>> partsOfSections = [];
    private Dictionary<string, W.BookmarkEnd> bookmarkEnds = new(StringComparer.Ordinal);
    private WordFrameGroup? currentFrame;

    private WordTemplateOutlineReader(MainDocumentPart mainPart)
    {
        this.mainPart = mainPart;
        foreach (var style in mainPart.StyleDefinitionsPart?.Styles?.Elements<W.Style>() ?? [])
            if (style.StyleType is "paragraph" && style.StyleId?.Value is { } id)
                this.paragraphStyles[id] = style;

        this.defaultParagraphStyleId = this.paragraphStyles.Values.FirstOrDefault(style => style.Default?.Value is true)?.StyleId?.Value;
    }

    /// <summary>
    /// Returns an entry of a list as the outline states it, so that an export finds the entry a model chose.
    /// </summary>
    /// <param name="entry">The entry, as the template states it.</param>
    /// <returns>The entry, shortened.</returns>
    internal static string ChoiceOf(string entry) => WordOutlineText.Shorten(entry, MAX_LABEL_LENGTH) ?? string.Empty;

    /// <summary>
    /// Reads the outline of a Word template.
    /// </summary>
    /// <param name="document">The template, opened for reading or for editing; nothing in it changes.</param>
    /// <returns>The outline, and where its places lie in this document.</returns>
    public static WordTemplateReading Read(WordprocessingDocument document) => document.MainDocumentPart is { } mainPart
        ? new WordTemplateOutlineReader(mainPart).ReadDocument()
        : new WordTemplateReading(new WordTemplateOutline(), new WordTemplateMap(new Dictionary<string, WordSlotHandle>(), [], new Dictionary<string, IReadOnlyList<WordField>>()));

    private WordTemplateReading ReadDocument()
    {
        var body = this.mainPart.Document?.Body;
        var blocks = body?.ChildElements.Where(IsBlock).ToList() ?? [];
        var sections = SectionsOf(body, blocks);
        var areas = sections.Select(WordTextArea.Of).ToList();

        foreach (var root in this.Roots())
        {
            foreach (var bookmark in root.Descendants<W.BookmarkStart>())
                if (bookmark.Name?.Value is { Length: > 0 } name)
                    this.bookmarkNames.Add(name);

            foreach (var formField in root.Descendants<W.FormFieldName>())
                if (formField.Val?.Value is { Length: > 0 } name)
                    this.formFieldNames.Add(name);
        }

        // Which section holds each block, and which blocks lie on the first page:
        var sectionOfBlock = new int[blocks.Count];
        var isOnFirstPage = new bool[blocks.Count];
        var section = 0;
        var isFirstPage = true;
        for (var index = 0; index < blocks.Count; index++)
        {
            if (index > 0 && (StartsNewPage(blocks[index]) || TextStartsOnNextPage(blocks[index])))
                isFirstPage = false;

            sectionOfBlock[index] = section;
            isOnFirstPage[index] = isFirstPage;
            if (EndsPage(blocks[index]))
                isFirstPage = false;

            if (!EndsSection(blocks[index]))
                continue;

            section = Math.Min(section + 1, sections.Count - 1);
            if (sections[section].GetFirstChild<W.SectionType>()?.Val?.Value != W.SectionMarkValues.Continuous)
                isFirstPage = false;
        }

        var firstHeading = blocks.FindIndex(block => this.HeadingLevelOf(block) is not null);

        // The body:
        if (body is not null)
            this.bookmarkEnds = EndsOfBookmarks(body);

        var bodyPart = this.mainPart.Uri.ToString();
        for (var index = 0; index < blocks.Count; index++)
        {
            var context = new WordOutlineContext(
                bodyPart,
                isOnFirstPage[index] ? "body, first page" : "body",
                isOnFirstPage[index] ? FIRST_PAGE : LATER_PAGES,
                areas[sectionOfBlock[index]],
                true,
                index,
                null,
                false,
                false,
                firstHeading < 0 || index < firstHeading,
                RowTable: RowTableOf(blocks[index]));

            this.VisitBlock(blocks[index], context);
        }

        this.currentFrame = null;
        this.ReadHeadersAndFooters(sections, areas);
        this.ReadNotes(this.mainPart.FootnotesPart, this.mainPart.FootnotesPart?.Footnotes, "footnotes", areas[^1]);
        this.ReadNotes(this.mainPart.EndnotesPart, this.mainPart.EndnotesPart?.Endnotes, "endnotes", areas[^1]);
        return this.Finish(blocks, sections, areas, sectionOfBlock, isOnFirstPage);
    }

    /// <summary>
    /// Walks the footnotes or the endnotes for the placeholders of AI Studio only.
    /// </summary>
    /// <remarks>
    /// A placeholder in a note takes no value by its name, see WordPlaceholderLayout: it becomes a slot so that a check
    /// of the template can report it. The notes come last, so that they move the IDs of no other slot.
    /// </remarks>
    private void ReadNotes(OpenXmlPart? part, OpenXmlElement? root, string location, WordTextArea area)
    {
        if (part is null || root is null)
            return;

        var context = new WordOutlineContext(part.Uri.ToString(), location, part.Uri.ToString(), area, false, null, null, false, false, true, IsInNote: true);
        foreach (var paragraph in root.Descendants<W.Paragraph>())
            this.VisitPlaceholders(paragraph, context);
    }

    /// <summary>
    /// Walks the headers and footers, in the order of the sections which show them: the first page, the others, the even pages.
    /// </summary>
    /// <remarks>
    /// A section which states no header or footer of a kind shows the one of the section before it. A header of the
    /// first page shows only in a section with a first page of its own, a header of even pages only when the document
    /// tells even and odd pages apart. A part shown by several sections is read once.
    /// </remarks>
    private void ReadHeadersAndFooters(IReadOnlyList<W.SectionProperties> sections, IReadOnlyList<WordTextArea> areas)
    {
        var tellsEvenPagesApart = this.mainPart.DocumentSettingsPart?.Settings?.GetFirstChild<W.EvenAndOddHeaders>().IsOn is true;
        var headers = new Dictionary<string, OpenXmlPart>(StringComparer.Ordinal);
        var footers = new Dictionary<string, OpenXmlPart>(StringComparer.Ordinal);
        var visited = new HashSet<OpenXmlPart>();
        var onFirstPage = new HashSet<OpenXmlPart>();
        var pendingParts = new List<PendingPart>();
        for (var index = 0; index < sections.Count; index++)
        {
            foreach (var reference in sections[index].Elements<W.HeaderReference>())
                if (this.PartOf(reference.Id?.Value) is { } part)
                    headers[reference.PageType] = part;

            foreach (var reference in sections[index].Elements<W.FooterReference>())
                if (this.PartOf(reference.Id?.Value) is { } part)
                    footers[reference.PageType] = part;

            var hasTitlePage = sections[index].GetFirstChild<W.TitlePage>().IsOn;
            var pageTypes = new List<string>();
            if (hasTitlePage)
                pageTypes.Add("first");

            pageTypes.Add("default");
            if (tellsEvenPagesApart)
                pageTypes.Add("even");

            var shown = this.partsOfSections[index] = [];
            foreach (var pageType in pageTypes)
            {
                foreach (var (kind, parts) in new[] { new PartsOfKind("header", headers), new PartsOfKind("footer", footers) })
                {
                    if (!parts.TryGetValue(pageType, out var part))
                        continue;

                    shown.Add(part);
                    if (index is 0 && pageType == (hasTitlePage ? "first" : "default"))
                        onFirstPage.Add(part);

                    if (visited.Add(part))
                        pendingParts.Add(new PendingPart(part, kind, pageType, areas[index]));
                }
            }
        }

        foreach (var (part, kind, pageType, area) in pendingParts)
        {
            if (part.RootElement is not { } root)
                continue;

            var location = pageType switch
            {
                "first" => $"{kind} of the first page",
                "even" => $"{kind} of even pages",

                _ => onFirstPage.Contains(part) ? $"{kind} of every page" : $"{kind} of the following pages",
            };

            var context = new WordOutlineContext(part.Uri.ToString(), location, onFirstPage.Contains(part) ? FIRST_PAGE : part.Uri.ToString(), area, false, null, null, false, false, true);
            this.bookmarkEnds = EndsOfBookmarks(root);
            this.VisitContainer(root, context);
            this.currentFrame = null;
        }
    }

    /// <summary>
    /// Returns the roots of the parts which hold text: the body, the headers, and the footers.
    /// </summary>
    private IEnumerable<OpenXmlElement> Roots()
    {
        if (this.mainPart.Document?.Body is { } body)
            yield return body;

        foreach (var header in this.mainPart.HeaderParts)
            if (header.Header is { } root)
                yield return root;

        foreach (var footer in this.mainPart.FooterParts)
            if (footer.Footer is { } root)
                yield return root;
    }

    private OpenXmlPart? PartOf(string? relationshipId) => !string.IsNullOrWhiteSpace(relationshipId) && this.mainPart.TryGetPartById(relationshipId, out var part) ? part : null;

    /// <summary>
    /// Returns the properties of the sections of the body, in their order: those which end a paragraph, then the last one.
    /// </summary>
    private static List<W.SectionProperties> SectionsOf(W.Body? body, IReadOnlyList<OpenXmlElement> blocks)
    {
        var sections = blocks.OfType<W.Paragraph>().Select(paragraph => paragraph.ParagraphProperties?.SectionProperties).OfType<W.SectionProperties>().ToList();
        sections.Add(body?.Elements<W.SectionProperties>().LastOrDefault() ?? new W.SectionProperties());
        return sections;
    }

    private static Dictionary<string, W.BookmarkEnd> EndsOfBookmarks(OpenXmlElement root)
    {
        var ends = new Dictionary<string, W.BookmarkEnd>(StringComparer.Ordinal);
        foreach (var end in root.Descendants<W.BookmarkEnd>())
            if (end.Id?.Value is { } id)
                ends.TryAdd(id, end);

        return ends;
    }

    private static bool IsBlock(OpenXmlElement element) => element is W.Paragraph or W.Table or W.SdtBlock;

    /// <summary>
    /// Returns the table of a block of the body whose rows may repeat for the entries of a collection: the block itself,
    /// or the only table which content controls around it hold, e.g., one which groups the table so that nobody changes
    /// it by accident.
    /// </summary>
    /// <remarks>
    /// The reader numbers the rows of this table alone, and the filler finds it the same way, so that both mean the same
    /// row. In a block of several tables, a number would not tell which one it counts in, so none of them repeats a row.
    /// </remarks>
    /// <param name="block">A block of the body.</param>
    /// <returns>The table; null when the block holds none or several.</returns>
    internal static W.Table? RowTableOf(OpenXmlElement block) => block is W.Table table ? table : TablesWithin(block).Take(2).ToList() is [var only] ? only : null;

    /// <summary>
    /// Returns the tables which content controls hold, also those within others, but not tables within tables.
    /// </summary>
    private static IEnumerable<W.Table> TablesWithin(OpenXmlElement container)
    {
        foreach (var child in container.ChildElements)
        {
            if (child is W.Table table)
                yield return table;
            else if (child is W.SdtBlock or W.SdtContentBlock or W.CustomXmlBlock)
                foreach (var inner in TablesWithin(child))
                    yield return inner;
        }
    }

    private static bool EndsSection(OpenXmlElement block) => block is W.Paragraph { ParagraphProperties.SectionProperties: not null };

    private static bool StartsNewPage(OpenXmlElement block) => block is W.Paragraph paragraph && paragraph.ParagraphProperties?.PageBreakBefore.IsOn is true;

    /// <summary>
    /// Determines whether the text of a block starts on the next page, because a page break comes before its first
    /// visible text, e.g., the mark where Word broke the page when it saved the file.
    /// </summary>
    private static bool TextStartsOnNextPage(OpenXmlElement block)
    {
        var breaksPage = false;
        foreach (var element in block.Descendants<OpenXmlElement>())
        {
            if (element is W.LastRenderedPageBreak || (element is W.Break { Type.Value: var type } && type == W.BreakValues.Page))
                breaksPage = true;
            else if (element is W.Text { Parent: W.Run run } text && !string.IsNullOrWhiteSpace(text.Text) && !WordOutlineText.IsHidden(run))
                return breaksPage;
        }

        return false;
    }

    private static bool EndsPage(OpenXmlElement block) => block.Descendants<W.LastRenderedPageBreak>().Any() || block.Descendants<W.Break>().Any(element => element.Type?.Value == W.BreakValues.Page);

    private static bool BreaksColumn(OpenXmlElement block) => block.Descendants<W.Break>().Any(element => element.Type?.Value == W.BreakValues.Column);

    /// <summary>
    /// A header or footer to read, and through which pages of which section it was found first.
    /// </summary>
    private sealed record PendingPart(OpenXmlPart Part, string Kind, string PageType, WordTextArea Area);

    /// <summary>
    /// The headers or the footers which the sections show so far, by the pages which show them.
    /// </summary>
    private sealed record PartsOfKind(string Kind, Dictionary<string, OpenXmlPart> Parts);

    /// <summary>
    /// The labels of a line in a header or footer, by the columns of a section or a table they stand above.
    /// </summary>
    /// <param name="Labels">The label above each column; null for a column without one.</param>
    /// <param name="LabeledColumns">How many columns have a label.</param>
    /// <param name="Bottom">Where the lowest label of the line ends, from the top edge of the page.</param>
    private sealed record ColumnLabelLine(IReadOnlyList<WordOutlineLabel?> Labels, int LabeledColumns, int Bottom);
}