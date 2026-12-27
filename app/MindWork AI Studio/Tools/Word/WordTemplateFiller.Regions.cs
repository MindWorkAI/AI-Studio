using AIStudio.Tools.TemplatePlaceholders;

using DocumentFormat.OpenXml;
using DocumentFormat.OpenXml.Packaging;

using DW = DocumentFormat.OpenXml.Drawing.Wordprocessing;
using W = DocumentFormat.OpenXml.Wordprocessing;

namespace AIStudio.Tools.Word;

internal static partial class WordTemplateFiller
{
    /// <summary>
    /// Fills a template as a whole: the content goes into its regions and into the slots which take it, the values
    /// into the other slots.
    /// </summary>
    /// <remarks>
    /// Before the first change, the filler reads the template again and checks that it still fits the analysis the
    /// plan was made for, and that every region and every slot which takes the content can be replaced. Only then
    /// does it change the document. Everything outside the regions stays as the template has it, unlike in
    /// WordDocumentWriter: the sections, the cover page, and the shapes keep their places. A slot within a region
    /// goes with it, so the filler leaves it out of the plan. The rows of aligned columns become a table, see
    /// WordAlignedColumns, or go into the table which the region is, see WordTableRows. The notice that AI generated
    /// the content, which the plan never names, ends the last place of the content, or else the body.
    /// </remarks>
    /// <param name="documentFile">The skeleton of the template, a .docx or a .dotx, positioned at its start; readable, writable, and seekable.</param>
    /// <param name="content">The content to export.</param>
    /// <param name="filling">What goes where, and what else filling needs.</param>
    /// <param name="headingLevels">The heading levels of the content, whose top level becomes the first heading level of the template.</param>
    /// <param name="logger">Where to report slots whose value the document lacks.</param>
    /// <param name="formulas">The Word formulas of the content and of what the AI task wrote; null to leave all formulas LaTeX.</param>
    /// <returns>FILLED with what the document lacks of the plan, or why the template stayed as it was.</returns>
    public static WordFillResult Fill(Stream documentFile, WordContent content, WordTemplateFilling filling, WordHeadingLevels headingLevels, ILogger logger, WordFormulas? formulas = null)
    {
        using var document = WordprocessingDocument.Open(documentFile, true);
        var mainPart = document.MainDocumentPart ?? throw new InvalidDataException("The file contains no Word document.");
        var root = mainPart.Document ?? throw new InvalidDataException("The file contains no Word document.");
        var body = root.Body ?? throw new InvalidDataException("The file contains no Word document.");

        var map = WordTemplateOutlineReader.Read(document).Map;
        if (!FitsTheAnalysis(map, filling))
            return WordFillResult.Of(WordFillOutcome.TEMPLATE_DIFFERS_FROM_ANALYSIS);

        var rewritten = filling.Plan.Rewritten;
        if (PlacesOf(map, filling.Plan, body) is not { } places || CollectionRowsOf(map, filling.Plan) is not { } collectionRows)
            return WordFillResult.Of(WordFillOutcome.TEMPLATE_NOT_SUPPORTED);

        var references = places.SelectMany(BlockReferencesOf).Concat(filling.Plan.Collections.SelectMany(collection => collection.Entries.SelectMany(entry => entry.Values.SelectMany(fill => fill.Blocks))));
        if (references.Any(block => block.Index < 0 || block.Index >= (block.IsRewritten ? rewritten.Count : content.Blocks.Count)))
            return WordFillResult.Of(WordFillOutcome.TEMPLATE_NOT_SUPPORTED);

        // A template (.dotx) becomes a document; everything else about it stays:
        if (document.DocumentType != WordprocessingDocumentType.Document)
            document.ChangeDocumentType(WordprocessingDocumentType.Document);

        var numbering = new WordNumbering(mainPart);
        var styles = WordStyles.Of(mainPart);
        var converter = new MarkdownWordConverter(mainPart, styles, numbering, formulas ?? WordFormulas.NONE, headingLevels.HeadingsCarryNumbers);

        // What ends the content, the notice that AI generated it and its footnotes, follows the text of the last region
        // which takes blocks, or else of the last slot which does, or else the last aligned columns, whose cells may
        // refer to the footnotes as well. It goes there whatever the plan left out, since the AI task never saw it:
        var endPlace = places.LastOrDefault(place => place.IsRegion && place.Rows is null) ?? places.LastOrDefault(place => place.Rows is null) ?? places.LastOrDefault();
        var converted = places.Select(place => place.Rows is { } rows
            ? AlignedColumnsOf(place, rows, content, rewritten, place == endPlace, converter, headingLevels.TopLevel)
            : converter.Convert(BlocksOf(place, content, rewritten, place == endPlace), headingLevels.TopLevel, TextWidthOf(place.Blocks[0], body))).ToList();

        var replaced = places.SelectMany(place => WordRegions.ElementsOf(place.Blocks)).ToHashSet();
        var runningHeads = WordRunningHeads.Of(converted.SelectMany(elements => elements), styles, headingLevels, headingLevels.TopLevel);
        var unwritten = FillSlots(document, map, WithoutSlotsWithin(filling.Plan, map, replaced), filling.UnfilledFields, filling.Culture, runningHeads);
        if (unwritten.Count > 0)
            logger.LogWarning("The export left {Count} slots of the Word template as unfilled ones, because the template marks them in a way AI Studio cannot write: {Slots}", unwritten.Count, string.Join(", ", unwritten));

        // Worked out before the regions change, while the bookmarks still mark what the fields repeat:
        var keptResults = KeptResultsOf(map, replaced);
        for (var index = 0; index < places.Count; index++)
        {
            WordRegions.Replace(places[index].Blocks, converted[index]);
            places[index].Also?.Invoke();
        }

        foreach (var edit in keptResults)
            edit();

        // The rows of collections repeat once their placeholders of no collection are filled, so that every copy shows them:
        var unwrittenFields = RepeatRows(collectionRows, content, rewritten, converter, headingLevels.TopLevel, mainPart, body,WordSlotText.PlaceholderStyleIdsOf(mainPart), takesTheEnd: places.Count is 0);
        if (unwrittenFields.Count > 0)
            logger.LogWarning("The export left {Count} fields of rows of the Word template unfilled, because their paragraphs changed meanwhile: {Slots}", unwrittenFields.Count, string.Join(", ", unwrittenFields));

        // Without any place for blocks, e.g., in a form whose slots take values only, the notice ends the body. No block
        // of the content went anywhere then, so no footnote is referred to:
        if (places.Count is 0 && collectionRows.Count is 0 && content.Disclosure.Count > 0)
            EndBodyWith(body, converter.Convert(content.Disclosure, headingLevels.TopLevel, null));

        WordTemplatePages.EmptyGeneratedLists(body.ChildElements.ToList());
        if (WordSettings.HoldsOutdatedFields(root))
            WordSettings.UpdateFieldsOnOpen(mainPart);

        KeepTextClearOfFooters(mainPart, body, converted, numbering);

        // Only now does the document refer to everything it keeps:
        WordPackageCleanup.RemoveWhatOnlyTheBodyUsed(mainPart);
        return new WordFillResult(WordFillOutcome.FILLED, filling.Plan.Omitted, unwritten.Concat(unwrittenFields).Select(id => PlaceNameOf(map.Slots[id].Slot)).ToList());
    }

    /// <summary>
    /// Returns what names a slot for the user: the marker of a placeholder, or else the label next to the slot, its
    /// name in the template, or its sample; empty when nothing names it.
    /// </summary>
    private static string PlaceNameOf(WordOutlineSlot slot) => slot switch
    {
        { Kind: WordSlotKind.PLACEHOLDER, Name: { Length: > 0 } name } => PlaceholderMarkers.MarkerOf(name),
        { Labels: [{ Length: > 0 } label, ..] } => label,
        { Name: { Length: > 0 } name } => name,
        { Sample: { Length: > 0 } sample } => sample,

        _ => string.Empty,
    };

    /// <summary>
    /// Whether the slots of a template are still those which the analysis read, by their fingerprints.
    /// </summary>
    private static bool FitsTheAnalysis(WordTemplateMap map, WordTemplateFilling filling)
    {
        var fingerprints = map.Fingerprints;
        return fingerprints.Count == filling.Fingerprints.Count && fingerprints.All(pair => filling.Fingerprints.TryGetValue(pair.Key, out var expected) && expected == pair.Value);
    }

    /// <summary>
    /// Returns where the content goes: the regions in the order of the body, then the slots which take the content.
    /// </summary>
    /// <returns>The places; null when one of them cannot be replaced.</returns>
    private static List<ContentPlace>? PlacesOf(WordTemplateMap map, WordFillPlan plan, W.Body body)
    {
        var places = new List<ContentPlace>();
        foreach (var region in plan.Regions.Values.OrderBy(region => region.FirstBlock))
        {
            if (region.FirstBlock < 0 || region.LastBlock >= map.Blocks.Count || region.LastBlock < region.FirstBlock)
                return null;

            var blocks = map.Blocks.Skip(region.FirstBlock).Take(region.LastBlock - region.FirstBlock + 1).ToList();
            if (!WordRegions.CanReplace(blocks))
                return null;

            if (region.Rows is null)
            {
                places.Add(new ContentPlace(blocks, region.Blocks, true, null));
                continue;
            }

            // A table takes the rows itself. Its section runs in a single column when the table is wider than any of
            // its columns, as the columns of a section would cut it off:
            if (blocks is [W.Table table])
            {
                if (SectionOf(table, body) is not { } tableSection || WordTableRows.PatternOf(table, region.KeptRows, region.KeptLastRows) is null || region.Rows.Any(row => row.Count != WordTableRows.ColumnWidthsOf(table).Count))
                    return null;

                var sectionColumns = WordTextArea.ColumnsOf(tableSection);
                var isTooWide = sectionColumns.Count > 1 && WordTableRows.ColumnWidthsOf(table).Sum() > sectionColumns.Max(column => column.Width);
                places.Add(new ContentPlace(blocks, [], true, isTooWide ? () => WordSections.SwitchToOneColumn(tableSection) : null, region.Rows, tableSection, region.KeptRows, region.KeptLastRows));
                continue;
            }

            // Aligned columns make up their section, which runs in a single column once they became a table:
            if (SectionOf(blocks[^1], body) is not { } section || region.Rows.Any(row => row.Count != WordTextArea.ColumnsOf(section).Count))
                return null;

            places.Add(new ContentPlace(blocks, [], true, () => WordSections.SwitchToOneColumn(section), region.Rows, section));
        }

        foreach (var (id, fill) in plan.Slots.Where(pair => pair.Value.Blocks.Count > 0).OrderBy(pair => pair.Key, StringComparer.Ordinal))
        {
            if (!map.Slots.TryGetValue(id, out var handle) || ContentPlaceOf(handle, fill.Blocks) is not { } place || !WordRegions.CanReplace(place.Blocks))
                return null;

            places.Add(place);
        }

        // Two places which share an element would replace it twice:
        var elements = places.SelectMany(place => WordRegions.ElementsOf(place.Blocks)).ToList();
        return elements.Distinct().Count() == elements.Count && !places.Any(place => place.Blocks.Any(block => block.Ancestors().Any(elements.Contains))) ? places : null;
    }

    /// <summary>
    /// Returns where a slot takes the content: the paragraphs within a bookmark, a paragraph with nothing but an
    /// empty bookmark, the content of a content control around paragraphs, of a cell, or of a text box.
    /// </summary>
    /// <returns>The place; null when the slot cannot take the content.</returns>
    private static ContentPlace? ContentPlaceOf(WordSlotHandle handle, IReadOnlyList<WordBlockReference> contentBlocks)
    {
        switch (handle.Slot.Kind)
        {
            case WordSlotKind.BOOKMARK when handle.Paragraphs.Count > 0:
                return new ContentPlace(handle.Paragraphs, contentBlocks, false, null);

            case WordSlotKind.BOOKMARK when handle.Elements is [W.BookmarkStart { Parent: W.Paragraph paragraph }] && WordOutlineText.OfParagraph(paragraph).Trim().Length is 0:
                return new ContentPlace([paragraph], contentBlocks, false, null);

            // A control of plain text holds a single paragraph at most:
            case WordSlotKind.CONTENT_CONTROL when handle.Elements is [W.SdtBlock { SdtContentBlock: { } blockContent } control] && control.SdtProperties?.GetFirstChild<W.SdtContentText>() is null:
                return new ContentPlace(BlocksWithin(blockContent), contentBlocks, false, () => control.SdtProperties?.RemoveAllChildren<W.ShowingPlaceholder>());

            case WordSlotKind.TABLE_CELL when handle.Elements is [W.TableCell cell]:
                return new ContentPlace(BlocksWithin(cell), contentBlocks, false, null);

            case WordSlotKind.TEXT_BOX when handle.Elements is [W.TextBoxContent box]:
                var olderCopy = OlderCopyOfTextBox(box);
                return new ContentPlace(BlocksWithin(box), contentBlocks, false, () => RemoveOlderCopy(olderCopy));

            // A placeholder alone in its paragraph, e.g., {{content}}, becomes the paragraphs of the content, also in a text
            // box or a content control:
            case WordSlotKind.PLACEHOLDER when handle.Slot.IsAlone && handle.Elements is [W.Paragraph placeholderParagraph]:
                var olderCopyOfBox = OlderCopyOfTextBox(placeholderParagraph);
                var controls = ControlsAround(placeholderParagraph);
                return new ContentPlace([placeholderParagraph], contentBlocks, false, () =>
                {
                    RemoveOlderCopy(olderCopyOfBox);
                    ShowTheirContent(controls);
                });

            default:
                return null;
        }
    }

    /// <summary>
    /// Returns a plan without the slots which lie within the replaced elements, since they go with them.
    /// </summary>
    /// <remarks>
    /// Filling such a slot first could even add to the document, e.g., the paragraphs of a frame for further lines.
    /// A slot of several places, e.g., fields of one document property, stays as long as one of them stays.
    /// </remarks>
    private static WordFillPlan WithoutSlotsWithin(WordFillPlan plan, WordTemplateMap map, IReadOnlySet<OpenXmlElement> replaced)
    {
        var within = map.Slots.Where(pair => LiesWithin(pair.Value, replaced)).Select(pair => pair.Key).ToHashSet(StringComparer.Ordinal);
        if (within.Count is 0)
            return plan;

        var slots = plan.Slots.Where(pair => pair.Value.Blocks.Count > 0 || !within.Contains(pair.Key)).ToDictionary(pair => pair.Key, pair => pair.Value, StringComparer.Ordinal);
        return plan with { Slots = slots, Unfilled = plan.Unfilled.Where(id => !within.Contains(id)).ToList() };
    }

    private static bool LiesWithin(WordSlotHandle handle, IReadOnlySet<OpenXmlElement> replaced)
    {
        var places = handle.Elements.Concat(handle.Paragraphs).Concat(handle.Fields.Select(field => field.Paragraph)).ToList();
        return places.Count > 0 && places.All(place => place.Ancestors().Prepend(place).Any(replaced.Contains));
    }

    /// <summary>
    /// Works out how the fields which repeat a bookmark within the replaced elements keep what they show, as text.
    /// </summary>
    /// <remarks>
    /// The bookmark wraps all of the new content then, see WordRegions; a field which repeated it would show all of
    /// that once Word updates it, e.g., a REF field in a header. Fields within the replaced elements go with them.
    /// </remarks>
    private static List<Action> KeptResultsOf(WordTemplateMap map, IReadOnlySet<OpenXmlElement> replaced) => replaced
        .SelectMany(element => element.Descendants().Prepend(element).OfType<W.BookmarkStart>())
        .Select(start => start.Name?.Value)
        .OfType<string>()
        .Distinct(StringComparer.OrdinalIgnoreCase)
        .Where(map.References.ContainsKey)
        .SelectMany(name => map.References[name])
        .Where(field => !field.Paragraph.Ancestors().Prepend(field.Paragraph).Any(replaced.Contains))
        .Select(WordFieldResults.KeepResultEditOf)
        .OfType<Action>()
        .ToList();

    /// <summary>
    /// Keeps the text of the sections which took content clear of the shapes of their footers.
    /// </summary>
    private static void KeepTextClearOfFooters(MainDocumentPart mainPart, W.Body body, IReadOnlyList<List<OpenXmlElement>> converted, WordNumbering numbering)
    {
        var sections = body.Elements<W.Paragraph>().Select(paragraph => paragraph.ParagraphProperties?.SectionProperties).OfType<W.SectionProperties>().ToList();
        if (body.Elements<W.SectionProperties>().LastOrDefault() is { } finalSection)
            sections.Add(finalSection);

        var withNewText = converted.Where(blocks => blocks.Count > 0).Select(blocks => SectionOf(blocks[^1], body)).OfType<W.SectionProperties>().ToHashSet();
        if (withNewText.Count > 0)
            WordFooterClearance.KeepTextClearOfFooters(mainPart, sections, withNewText, new WordLayoutEstimate(mainPart.StyleDefinitionsPart?.Styles, numbering));
    }

    /// <summary>
    /// Returns the properties of the section which holds an element of the body or of something within it; null for
    /// an element outside the body, e.g., in a header.
    /// </summary>
    private static W.SectionProperties? SectionOf(OpenXmlElement element, W.Body body)
    {
        var block = element.Parent == body ? element : element.Ancestors().FirstOrDefault(ancestor => ancestor.Parent == body);
        if (block is null)
            return null;

        return block.ElementsAfter().Prepend(block).OfType<W.Paragraph>().Select(paragraph => paragraph.ParagraphProperties?.SectionProperties).OfType<W.SectionProperties>().FirstOrDefault()
               ?? body.Elements<W.SectionProperties>().LastOrDefault();
    }

    /// <summary>
    /// Adds elements at the end of the body, before the properties of its last section.
    /// </summary>
    private static void EndBodyWith(W.Body body, IEnumerable<OpenXmlElement> elements)
    {
        var lastSection = body.Elements<W.SectionProperties>().LastOrDefault();
        foreach (var element in elements)
        {
            if (lastSection is null)
                body.AppendChild(element);
            else
                lastSection.InsertBeforeSelf(element);
        }
    }

    /// <summary>
    /// Returns the Markdown blocks which end the content wherever it goes: the notice that AI generated it, then its footnotes.
    /// </summary>
    private static List<Markdig.Syntax.Block> EndOf(WordContent content) => content.Footnotes is { } footnotes ? [..content.Disclosure, footnotes] : [..content.Disclosure];

    /// <summary>
    /// Converts the rows of a region of aligned columns into a table, followed by what ends the content when it goes
    /// there, see EndOf, and by a paragraph where the table would otherwise end a section or the body, or meet another
    /// table. The rows of a region which is a table go into a copy of it, see WordTableRows; those of the columns of a
    /// section into a table of their own, see WordAlignedColumns. A cell takes its blocks, then its Markdown, which
    /// refers to the footnotes and the targets of links of the content, see WordContent.ParseWritten.
    /// </summary>
    private static List<OpenXmlElement> AlignedColumnsOf(ContentPlace place, IReadOnlyList<IReadOnlyList<WordCellFill>> rows, WordContent content, IReadOnlyList<string> rewritten, bool takesTheEnd, MarkdownWordConverter converter, int topHeadingLevel)
    {
        List<OpenXmlElement> elements;
        int textWidth;
        if (place.Blocks is [W.Table template])
        {
            var pattern = WordTableRows.PatternOf(template, place.KeptRows, place.KeptLastRows)!;
            var widths = WordTableRows.CellWidthsOf(template, pattern);
            var cellStyles = WordTableRows.StylesOf(pattern);
            var cells = rows.Select(IReadOnlyList<List<OpenXmlElement>> (row) => row.Select((cell, index) => WordAlignedColumns.InStyle(converter.Convert(BlocksOf(cell, content, rewritten), topHeadingLevel, widths[index]), cellStyles[index])).ToList()).ToList();
            elements = WordTableRows.TableOf(template, place.KeptRows, place.KeptLastRows, cells) is { } table ? [table] : [];

            // The text after the table runs at least as wide as the table:
            textWidth = WordTableRows.ColumnWidthsOf(template).Sum();
        }
        else
        {
            var columns = WordTextArea.ColumnsOf(place.Section!);
            var styles = WordAlignedColumns.StylesOf(place.Blocks, columns.Count);
            var cells = rows.Select(IReadOnlyList<List<OpenXmlElement>> (row) => row.Select((cell, index) => WordAlignedColumns.InStyle(converter.Convert(BlocksOf(cell, content, rewritten), topHeadingLevel, columns[index].Width), styles[index])).ToList()).ToList();
            elements = cells.Count > 0 ? [WordAlignedColumns.TableOf(cells, columns)] : [];

            // The section runs in a single column once the columns became a table:
            textWidth = columns.Sum(column => column.Width);
        }

        if (takesTheEnd && EndOf(content) is { Count: > 0 } end)
            elements.AddRange(converter.Convert(end, topHeadingLevel, textWidth));

        var last = place.Blocks[^1];
        var next = last.ElementsAfter().FirstOrDefault(element => !WordParagraphText.MarksRange(element));
        if (elements.LastOrDefault() is not W.Paragraph && (elements.Count is 0 || last is W.Paragraph { ParagraphProperties.SectionProperties: not null } || next is not W.Paragraph))
            elements.Add(new W.Paragraph());

        return elements;
    }

    /// <summary>
    /// Returns the width in which the text of a place runs: that of its text box, or else that of its cell or of the
    /// narrowest column of its section, whichever is narrower.
    /// </summary>
    /// <remarks>
    /// A cell counts when it states its width, as Word does for the tables it writes. The margins within a text box
    /// or a cell are left out, since the width only limits how far a list moves in.
    /// </remarks>
    /// <param name="block">The first block of the place.</param>
    /// <param name="body">The body of the document.</param>
    /// <returns>The width, in twentieths of a point; null when nothing states it, e.g., for a cell of a header.</returns>
    private static int? TextWidthOf(OpenXmlElement block, W.Body body)
    {
        if (block.Ancestors<W.TextBoxContent>().Any())
        {
            var shape = block.Ancestors().FirstOrDefault(ancestor => ancestor is DW.Anchor or DW.Inline);
            return shape?.GetFirstChild<DW.Extent>()?.Cx?.Value is { } shapeWidth ? (int)(shapeWidth / WordTextArea.EMU_PER_TWIP) : null;
        }

        var widths = new List<int>();
        if (block.Ancestors<W.TableCell>().FirstOrDefault()?.TableCellProperties?.TableCellWidth is { } cellWidth && cellWidth.Type?.Value == W.TableWidthUnitValues.Dxa && WordNumbers.Read(cellWidth.Width?.Value) is { } width and > 0)
            widths.Add(width);

        if (SectionOf(block, body) is { } section)
            widths.Add(WordTextArea.NarrowestColumnWidthOf(section));

        return widths.Count > 0 ? widths.Min() : null;
    }

    private static List<OpenXmlElement> BlocksWithin(OpenXmlElement container) => container.ChildElements.Where(child => child is W.Paragraph or W.Table or W.SdtBlock).ToList();

    /// <summary>
    /// Returns the Markdown blocks which go into a place: those of the content as they are, and those the AI task wrote
    /// anew, read so that they refer to the footnotes and links of the content, followed by what ends the content when
    /// it goes there, see EndOf.
    /// </summary>
    private static List<Markdig.Syntax.Block> BlocksOf(ContentPlace place, WordContent content, IReadOnlyList<string> rewritten, bool takesTheEnd)
    {
        var blocks = BlocksOf(place.ContentBlocks, content, rewritten);
        if (takesTheEnd)
            blocks.AddRange(EndOf(content));

        return blocks;
    }

    /// <summary>
    /// Returns the Markdown blocks which go into a cell of aligned columns: its blocks, then the Markdown the AI task wrote for it.
    /// </summary>
    private static List<Markdig.Syntax.Block> BlocksOf(WordCellFill cell, WordContent content, IReadOnlyList<string> rewritten)
    {
        var blocks = BlocksOf(cell.Blocks, content, rewritten);
        if (cell.Markdown.Length > 0)
            blocks.AddRange(content.ParseWritten(cell.Markdown));

        return blocks;
    }

    private static List<Markdig.Syntax.Block> BlocksOf(IReadOnlyList<WordBlockReference> references, WordContent content, IReadOnlyList<string> rewritten) => references.SelectMany(block => block.IsRewritten ? content.ParseWritten(rewritten[block.Index]) : [content.Blocks[block.Index]]).ToList();

    /// <summary>
    /// Returns the blocks of the content and those written anew which go into a place, also into the cells of its rows.
    /// </summary>
    private static IEnumerable<WordBlockReference> BlockReferencesOf(ContentPlace place) => place.ContentBlocks.Concat(place.Rows?.SelectMany(row => row.SelectMany(cell => cell.Blocks)) ?? []);

    /// <summary>
    /// A place of a template which takes blocks of the content: a region, or a slot which takes the content itself.
    /// </summary>
    /// <param name="Blocks">The blocks of the template which the content replaces.</param>
    /// <param name="ContentBlocks">The blocks of the content or those written anew which go there.</param>
    /// <param name="IsRegion">Whether the place is a region of the body.</param>
    /// <param name="Also">What else changes once the content is there, e.g., a content control stops showing its placeholder; null for nothing.</param>
    /// <param name="Rows">The rows of a region of aligned columns, with a cell for each column; null for a place which takes blocks.</param>
    /// <param name="Section">The section which holds a region of aligned columns; null for any other place.</param>
    /// <param name="KeptRows">How many rows at the top of the table of a region stay as they are; 0 for any other place.</param>
    /// <param name="KeptLastRows">How many rows at the end of the table of a region stay as they are; 0 for any other place.</param>
    private sealed record ContentPlace(IReadOnlyList<OpenXmlElement> Blocks, IReadOnlyList<WordBlockReference> ContentBlocks, bool IsRegion, Action? Also, IReadOnlyList<IReadOnlyList<WordCellFill>>? Rows = null, W.SectionProperties? Section = null, int KeptRows = 0, int KeptLastRows = 0);
}