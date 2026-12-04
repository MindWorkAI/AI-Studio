using AIStudio.Tools.TemplatePlaceholders;

using DocumentFormat.OpenXml;
using DocumentFormat.OpenXml.Packaging;

using W =DocumentFormat.OpenXml.Wordprocessing;

namespace AIStudio.Tools.Word;

internal static partial class WordTemplateFiller
{
    /// <summary>
    /// The namespace of the IDs which Word 2010 and later give paragraphs, which a copy must not repeat.
    /// </summary>
    private const string WORD_2010_NAMESPACE = "http://schemas.microsoft.com/office/word/2010/wordml";

    /// <summary>
    /// Returns the rows which repeat for each entry, as the plan names them, with the fields of their collections.
    /// </summary>
    /// <remarks>
    /// The fields are found before anything changes, by their paragraph and their place among the placeholders of
    /// collections in it, so that every copy of a row fills exactly the fields which the layout gives its collection.
    /// </remarks>
    /// <returns>The rows; null when the template lacks one of them or one of their fields.</returns>
    private static List<CollectionRow>? CollectionRowsOf(WordTemplateMap map, WordFillPlan plan)
    {
        var rows = new List<CollectionRow>();
        foreach (var fill in plan.Collections)
        {
            if (fill.Block < 0 || fill.Block >= map.Blocks.Count || WordTemplateOutlineReader.RowTableOf(map.Blocks[fill.Block]) is not { } table || table.Elements<W.TableRow>().ElementAtOrDefault(fill.Row - 1) is not { } row)
                return null;

            var fields = new List<RowField>();
            foreach (var slotId in fill.FieldSlots)
            {
                if (!map.Slots.TryGetValue(slotId, out var handle) || handle is not { Marker: { } marker, Elements: [W.Paragraph paragraph] } || !paragraph.Ancestors<W.TableRow>().Contains(row))
                    return null;

                var markers = CollectionMarkersOf(WordRunText.Of(paragraph).Text);
                var position = markers.FindIndex(found => found.Start == marker.Start);
                if (position < 0)
                    return null;

                fields.Add(new RowField(slotId, paragraph, position, markers.Count));
            }

            rows.Add(new CollectionRow(map.Blocks[fill.Block], table, row, fill, fields));
        }

        return rows;
    }

    /// <summary>
    /// Finds the placeholders of collections in the plain text of the runs of a paragraph, see WordRunText.
    /// </summary>
    private static List<PlaceholderMarker> CollectionMarkersOf(string text) => PlaceholderMarkers.Find(text).Where(marker => marker.Placeholder is { } placeholder && PlaceholderCatalog.CollectionOf(placeholder.Name) is not null).ToList();

    /// <summary>
    /// Repeats each row of a collection for its entries: each entry fills a copy of the row, then the row goes, while
    /// every other row of the table stays, e.g., a row which names the columns or one with a sum.
    /// </summary>
    /// <remarks>
    /// A copy keeps the properties, the formatting, and the fixed text of the row, e.g., "Responsible:" before a
    /// field; the fields of the collection take the values of the entry, and a field which the entry leaves out
    /// stays empty. Any other placeholder of a collection stays as it is, as the check of the template reports it,
    /// e.g., a field of another collection or a second field of the same blocks. Placeholders of no collection were
    /// filled before, in the row itself. A paragraph whose placeholders of collections changed meanwhile, e.g., by a
    /// value which looks like one, keeps them, and its fields count among the places the document lacks. A table
    /// without any row left goes, and so do content controls around it which hold nothing else. Without another place
    /// for it, what ends the content follows the last table, after the content controls around it: the notice that AI
    /// generated it and its footnotes.
    /// </remarks>
    /// <returns>The IDs of the slots of the fields which no copy of their row could take.</returns>
    private static List<string> RepeatRows(IReadOnlyList<CollectionRow> rows, WordContent content, IReadOnlyList<string> rewritten, MarkdownWordConverter converter, int topHeadingLevel, MainDocumentPart mainPart, W.Body body, IReadOnlySet<string> placeholderStyleIds, bool takesTheEnd)
    {
        var unwritten = new List<string>();
        if (rows.Count is 0)
            return unwritten;

        var drawingIds = WordDrawingIds.Of(mainPart);
        for (var index = 0; index < rows.Count; index++)
        {
            var table = rows[index].Table;
            var pattern = rows[index].Row;
            KeepOuterMarks(pattern);

            // A copy holds the paragraphs of the row in the same order, so the place of a paragraph finds its copy:
            var paragraphs = pattern.Descendants<W.Paragraph>().ToList();
            var fields = new Dictionary<int, HashSet<int>>();
            foreach (var field in rows[index].Fields)
            {
                var paragraphIndex = paragraphs.IndexOf(field.Paragraph);
                if (paragraphIndex < 0 || CollectionMarkersOf(WordRunText.Of(field.Paragraph).Text).Count != field.Count)
                {
                    unwritten.Add(field.SlotId);
                    continue;
                }

                if (!fields.TryGetValue(paragraphIndex, out var positions))
                {
                    positions = [];
                    fields[paragraphIndex] = positions;
                }

                positions.Add(field.Position);
            }

            OpenXmlElement anchor = pattern;
            foreach (var entry in rows[index].Collection.Entries)
            {
                var copy = CopyOf(pattern, drawingIds);
                anchor.InsertAfterSelf(copy);
                anchor = copy;
                FillRow(copy, fields, entry, content, rewritten, converter, topHeadingLevel, body, placeholderStyleIds);
            }

            pattern.Remove();
            if (takesTheEnd && index == rows.Count - 1 && EndOf(content) is { Count: > 0 } end)
            {
                // After the content controls around the table, which may keep anybody from changing what they hold:
                var after = rows[index].Block;
                foreach (var element in converter.Convert(end, topHeadingLevel, null))
                {
                    after.InsertAfterSelf(element);
                    after = element;
                }
            }

            if (table.Elements<W.TableRow>().Any())
                continue;

            table.Remove();
            if (rows[index].Block != table && !rows[index].Block.Descendants().Any(element => element is W.Paragraph or W.Table))
                rows[index].Block.Remove();
        }

        return unwritten;
    }

    /// <summary>
    /// Moves the marks of ranges which reach beyond a row out of it, between the rows of its table, so that they keep
    /// marking their ranges once the row goes; marks whose ranges lie within the row go with it.
    /// </summary>
    private static void KeepOuterMarks(W.TableRow row)
    {
        var marks = row.Descendants().Where(WordParagraphText.MarksRange).ToList();
        foreach (var mark in marks.Where(mark => IdOf(mark) is { } id && !marks.Any(other => other != mark && other.LocalName != mark.LocalName && IdOf(other) == id)))
        {
            mark.Remove();
            row.InsertBeforeSelf(mark);
        }
    }

    private static string? IdOf(OpenXmlElement mark) => mark.GetAttributes().FirstOrDefault(attribute => attribute.LocalName == "id").Value;

    /// <summary>
    /// Returns a copy of a row, without the marks of ranges, the marks of tracked changes of the row and its cells,
    /// and the IDs of its paragraphs, with IDs of its own for its drawings, e.g., a picture or a text box, and with a
    /// height which grows with its text.
    /// </summary>
    private static W.TableRow CopyOf(W.TableRow row, WordDrawingIds drawingIds)
    {
        var copy = (W.TableRow)row.CloneNode(true);
        foreach (var mark in copy.Descendants().Where(WordParagraphText.MarksRange).ToList())
            mark.Remove();

        if (copy.TableRowProperties is { } properties)
            WordTableRows.PrepareCopy(properties);

        foreach (var cellProperties in copy.Descendants<W.TableCellProperties>())
            WordTableRows.RemoveRevisions(cellProperties);

        foreach (var paragraph in copy.Descendants<W.Paragraph>())
        {
            paragraph.RemoveAttribute("paraId", WORD_2010_NAMESPACE);
            paragraph.RemoveAttribute("textId", WORD_2010_NAMESPACE);
        }

        drawingIds.Renew(copy);
        return copy;
    }

    /// <summary>
    /// Fills the fields of a collection in a copy of its row with the values of one entry.
    /// </summary>
    /// <param name="row">The copy of the row.</param>
    /// <param name="fieldsOfRow">Where the fields lie: by the place of their paragraph among those of the row, their places among the placeholders of collections in it.</param>
    /// <param name="entry">The values of the fields of the entry, by the names of their placeholders.</param>
    /// <param name="content">The content of the export, whose blocks a field may take.</param>
    /// <param name="rewritten">The Markdown of the blocks which the AI wrote anew.</param>
    /// <param name="converter">Turns the blocks into paragraphs of the template.</param>
    /// <param name="topHeadingLevel">The top heading level of the content.</param>
    /// <param name="body">The body of the document, for the width in which a field's text runs.</param>
    /// <param name="placeholderStyleIds">The IDs of the styles which mark placeholder text, which a value does not take along.</param>
    private static void FillRow(W.TableRow row, IReadOnlyDictionary<int, HashSet<int>> fieldsOfRow, IReadOnlyDictionary<string, WordSlotFill> entry, WordContent content, IReadOnlyList<string> rewritten, MarkdownWordConverter converter, int topHeadingLevel, W.Body body, IReadOnlySet<string> placeholderStyleIds)
    {
        var paragraphs = row.Descendants<W.Paragraph>().ToList();
        foreach (var ofParagraph in fieldsOfRow)
        {
            var paragraph = paragraphs[ofParagraph.Key];
            var text = WordRunText.Of(paragraph);
            var fields = CollectionMarkersOf(text.Text).Where((_, position) => ofParagraph.Value.Contains(position)).ToList();
            if (fields.Count is 0)
                continue;

            // A field which takes blocks, alone in its paragraph, becomes the paragraphs of its blocks, in the style of that paragraph:
            var visible = WordOutlineText.OfParagraph(paragraph).Trim();
            if (fields is [var only] && visible == text.Text.Substring(only.Start, only.Length) && entry.TryGetValue(only.Placeholder!.Name, out var blocksFill) && blocksFill.Blocks.Count > 0)
            {
                var converted = WordAlignedColumns.InStyle(converter.Convert(BlocksOf(blocksFill.Blocks, content, rewritten), topHeadingLevel, TextWidthOf(paragraph, body)), paragraph.ParagraphProperties?.ParagraphStyleId?.Val?.Value);
                foreach (var element in converted)
                    paragraph.InsertBeforeSelf(element);

                var container = paragraph.Parent;
                paragraph.Remove();
                if (container is W.TableCell && container.LastChild is not W.Paragraph)
                    container.Append(new W.Paragraph());

                continue;
            }

            for (var index = fields.Count - 1; index >= 0; index--)
            {
                var marker = fields[index];
                var placeholder = marker.Placeholder!;
                var isAlone = visible == text.Text.Substring(marker.Start, marker.Length);
                var value = entry.TryGetValue(placeholder.Name, out var fill) && fill.Blocks.Count is 0 ? ShownTextOf(fill.Text, placeholder.Kind is TemplatePlaceholderKind.LIST, isAlone) : null;
                WordRunText.Replace(text, marker.Start, marker.Length, run => value is null ? [] : [WordSlotText.RunOf(value, WordSlotText.LookOf([run], paragraph, placeholderStyleIds))]);
            }
        }
    }

    /// <summary>
    /// A row which repeats for each entry, in the table which holds it, with the fields of its collection.
    /// </summary>
    /// <param name="Block">The block of the body which holds the table: the table itself, or content controls around it.</param>
    /// <param name="Table">The table which holds the row.</param>
    /// <param name="Row">The row.</param>
    /// <param name="Collection">The entries of the collection.</param>
    /// <param name="Fields">The fields of the collection in the row.</param>
    private sealed record CollectionRow(OpenXmlElement Block, W.Table Table, W.TableRow Row, WordCollectionFill Collection, IReadOnlyList<RowField> Fields);

    /// <summary>
    /// A field of a collection in its row, as the template had it before anything changed.
    /// </summary>
    /// <param name="SlotId">The ID of the slot of the field.</param>
    /// <param name="Paragraph">The paragraph of the row which holds the field.</param>
    /// <param name="Position">The place of the field among the placeholders of collections in the paragraph, starting with 0.</param>
    /// <param name="Count">How many placeholders of collections the paragraph held.</param>
    private sealed record RowField(string SlotId, W.Paragraph Paragraph, int Position, int Count);
}