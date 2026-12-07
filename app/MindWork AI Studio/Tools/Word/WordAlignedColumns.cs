using DocumentFormat.OpenXml;

using W = DocumentFormat.OpenXml.Wordprocessing;

namespace AIStudio.Tools.Word;

/// <summary>
/// Writes the rows of a region of aligned columns as a table without borders, whose columns lie where those of the
/// section did.
/// </summary>
/// <remarks>
/// Some templates run a section in columns whose text belongs together line by line, e.g., entries on the left and
/// the notes on them in a narrow column on the right. Word lets the text of one column flow into the next, so a note
/// stays at the height of its entry only as long as nobody changes the text above it. A table keeps each row
/// together instead. It has no style and no borders, and its cells lie exactly where the columns did: each one is as
/// wide as its column and the space after it, which its margin on the right keeps free. So the section switches to a
/// single column, see WordSections.SwitchToOneColumn. Unlike other content, the table carries formatting of its own,
/// because no style of the template describes it; its paragraphs take the styles which the sample uses in its columns.
/// </remarks>
internal static class WordAlignedColumns
{
    /// <summary>
    /// Returns the style of the sample text in each column: that of the first paragraph with text before, between,
    /// or after the breaks of the columns.
    /// </summary>
    /// <param name="blocks">The blocks of the region.</param>
    /// <param name="columnCount">How many columns the section has.</param>
    /// <returns>The ID of the style for each column; null for the default style.</returns>
    public static List<string?> StylesOf(IReadOnlyList<OpenXmlElement> blocks, int columnCount)
    {
        var styles = new string?[columnCount];
        var isKnown = new bool[columnCount];
        var column = 0;
        foreach (var paragraph in blocks.SelectMany(block => block is W.Paragraph own ? Enumerable.Repeat(own, 1) : block.Descendants<W.Paragraph>()))
        {
            if (column >= columnCount)
                break;

            if (!isKnown[column] && WordOutlineText.OfParagraph(paragraph).Trim().Length > 0)
            {
                styles[column] = paragraph.ParagraphProperties?.ParagraphStyleId?.Val?.Value;
                isKnown[column] = true;
            }

            if (paragraph.Descendants<W.Break>().Any(element => element.Type?.Value == W.BreakValues.Column))
                column++;
        }

        return styles.ToList();
    }

    /// <summary>
    /// Gives the paragraphs of the content of a cell without a style of their own the style of their column.
    /// </summary>
    /// <param name="content">The paragraphs and tables of the cell.</param>
    /// <param name="styleId">The ID of the style of the column; null for the default style.</param>
    /// <returns>The content.</returns>
    public static List<OpenXmlElement> InStyle(List<OpenXmlElement> content, string? styleId)
    {
        if (styleId is null)
            return content;

        foreach (var paragraph in content.OfType<W.Paragraph>().Where(paragraph => paragraph.ParagraphProperties?.ParagraphStyleId is null))
        {
            var properties = paragraph.ParagraphProperties ?? paragraph.PrependChild(new W.ParagraphProperties());
            properties.ParagraphStyleId = new W.ParagraphStyleId { Val = styleId };
        }

        return content;
    }

    /// <summary>
    /// Builds the table of the rows.
    /// </summary>
    /// <param name="rows">The content of each cell of each row, every row with a cell for each column; each content ends with a paragraph.</param>
    /// <param name="columns">The columns of the section, from left to right.</param>
    /// <returns>The table.</returns>
    public static W.Table TableOf(IReadOnlyList<IReadOnlyList<List<OpenXmlElement>>> rows, IReadOnlyList<WordColumn> columns)
    {
        var widths = columns.Select(column => column.Width + column.SpaceAfter).ToList();
        var table = new W.Table(
            new W.TableProperties
            {
                TableWidth = new W.TableWidth { Width = WordNumbers.Write(widths.Sum()), Type = W.TableWidthUnitValues.Dxa },
                TableIndentation = new W.TableIndentation { Width = 0, Type = W.TableWidthUnitValues.Dxa },
                TableBorders = new W.TableBorders(
                    new W.TopBorder { Val = W.BorderValues.Nil },
                    new W.LeftBorder { Val = W.BorderValues.Nil },
                    new W.BottomBorder { Val = W.BorderValues.Nil },
                    new W.RightBorder { Val = W.BorderValues.Nil },
                    new W.InsideHorizontalBorder { Val = W.BorderValues.Nil },
                    new W.InsideVerticalBorder { Val = W.BorderValues.Nil }),
                TableLayout = new W.TableLayout { Type = W.TableLayoutValues.Fixed },
                TableCellMarginDefault = new W.TableCellMarginDefault(
                    new W.TableCellLeftMargin { Width = 0, Type = W.TableWidthValues.Dxa },
                    new W.TableCellRightMargin { Width = 0, Type = W.TableWidthValues.Dxa }),
            },
            new W.TableGrid(widths.Select(width => new W.GridColumn { Width = WordNumbers.Write(width) })));

        foreach (var row in rows)
            table.Append(new W.TableRow(columns.Select((column, index) => CellOf(row[index], column))));

        return table;
    }

    /// <summary>
    /// Builds a cell as wide as its column and the space after it, which its margin on the right keeps free.
    /// </summary>
    private static W.TableCell CellOf(List<OpenXmlElement> content, WordColumn column)
    {
        var properties = new W.TableCellProperties { TableCellWidth = new W.TableCellWidth { Width = WordNumbers.Write(column.Width + column.SpaceAfter), Type = W.TableWidthUnitValues.Dxa } };
        if (column.SpaceAfter > 0)
            properties.TableCellMargin = new W.TableCellMargin(new W.RightMargin { Width = WordNumbers.Write(column.SpaceAfter), Type = W.TableWidthUnitValues.Dxa });

        var cell = new W.TableCell(properties);
        cell.Append(content);
        return cell;
    }
}