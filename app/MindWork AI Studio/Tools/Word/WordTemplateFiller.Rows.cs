using AIStudio.Tools.TemplatePlaceholders;

using DocumentFormat.OpenXml;

using W = DocumentFormat.OpenXml.Wordprocessing;

namespace AIStudio.Tools.Word;

internal static partial class WordTemplateFiller
{
    /// <summary>
    /// The namespace of the IDs which Word 2010 and later give paragraphs, which a copy must not repeat.
    /// </summary>
    private const string WORD_2010_NAMESPACE = "http://schemas.microsoft.com/office/word/2010/wordml";

    /// <summary>
    /// Returns the rows which repeat for each entry, as the plan names them.
    /// </summary>
    /// <returns>The rows; null when the template lacks one of them.</returns>
    private static List<CollectionRow>? CollectionRowsOf(WordTemplateMap map, WordFillPlan plan)
    {
        var rows = new List<CollectionRow>();
        foreach (var fill in plan.Collections)
        {
            if (fill.Block < 0 || fill.Block >= map.Blocks.Count || map.Blocks[fill.Block] is not W.Table table || table.Elements<W.TableRow>().ElementAtOrDefault(fill.Row - 1) is not { } row)
                return null;

            rows.Add(new CollectionRow(table, row, fill));
        }

        return rows;
    }

    /// <summary>
    /// Repeats each row of a collection for its entries: each entry fills a copy of the row, then the row goes, while
    /// every other row of the table stays, e.g., a row which names the columns or one with a sum.
    /// </summary>
    /// <remarks>
    /// A copy keeps the properties, the formatting, and the fixed text of the row, e.g., "Responsible:" before a
    /// field; its placeholders of the collection take the values of the entry, and a field which the entry leaves out
    /// stays empty. Placeholders of no collection were filled before, in the row itself. A table without any row left
    /// goes. Without another place for it, what ends the content follows the last table: the notice that AI generated
    /// it and its footnotes.
    /// </remarks>
    private static void RepeatRows(IReadOnlyList<CollectionRow> rows, WordContent content, IReadOnlyList<string> rewritten, MarkdownWordConverter converter, int topHeadingLevel, W.Body body, IReadOnlySet<string> placeholderStyleIds, bool takesTheEnd)
    {
        for (var index = 0; index < rows.Count; index++)
        {
            var table = rows[index].Table;
            var pattern = rows[index].Row;
            KeepOuterMarks(pattern);

            OpenXmlElement anchor = pattern;
            foreach (var entry in rows[index].Collection.Entries)
            {
                var copy = CopyOf(pattern);
                anchor.InsertAfterSelf(copy);
                anchor = copy;
                FillRow(copy, entry, content, rewritten, converter, topHeadingLevel, body, placeholderStyleIds);
            }

            pattern.Remove();
            if (takesTheEnd && index == rows.Count - 1 && EndOf(content) is { Count: > 0 } end)
            {
                OpenXmlElement after = table;
                foreach (var element in converter.Convert(end, topHeadingLevel, null))
                {
                    after.InsertAfterSelf(element);
                    after = element;
                }
            }

            if (!table.Elements<W.TableRow>().Any())
                table.Remove();
        }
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
    /// and the IDs of its paragraphs, and with a height which grows with its text.
    /// </summary>
    private static W.TableRow CopyOf(W.TableRow row)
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

        return copy;
    }

    /// <summary>
    /// Fills the placeholders of a collection in a copy of its row with the values of one entry.
    /// </summary>
    private static void FillRow(W.TableRow row, IReadOnlyDictionary<string, WordSlotFill> entry, WordContent content, IReadOnlyList<string> rewritten, MarkdownWordConverter converter, int topHeadingLevel, W.Body body, IReadOnlySet<string> placeholderStyleIds)
    {
        foreach (var paragraph in row.Descendants<W.Paragraph>().ToList())
        {
            var text = WordRunText.Of(paragraph);
            var fields = PlaceholderMarkers.Find(text.Text).Where(marker => marker.Placeholder is { } placeholder && PlaceholderCatalog.CollectionOf(placeholder.Name) is not null).ToList();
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
    /// A row which repeats for each entry, in the table which holds it.
    /// </summary>
    private sealed record CollectionRow(W.Table Table, W.TableRow Row, WordCollectionFill Collection);
}