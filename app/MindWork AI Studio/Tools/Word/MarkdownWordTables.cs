using DocumentFormat.OpenXml;

using Markdig.Extensions.Tables;

using W = DocumentFormat.OpenXml.Wordprocessing;

namespace AIStudio.Tools.Word;

/// <summary>
/// Converts the tables of Markdown into tables of a Word document, which take the table style of the template and the width of the text.
/// </summary>
/// <param name="styles">The styles of the template.</param>
internal sealed class MarkdownWordTables(WordStyles styles)
{
    /// <summary>
    /// The width of a table, in fiftieths of a percent of the width of the text: all of it.
    /// </summary>
    private const int FULL_TABLE_WIDTH = 5000;

    /// <summary>
    /// The width the columns of a table share, in twentieths of a point. Only the proportions of the
    /// columns count: the table spans the width of the text, which Word and LibreOffice divide accordingly.
    /// </summary>
    private const int GRID_WIDTH = 9000;

    /// <summary>
    /// What the table style of the template shows of a table: the look of the header row and banded rows, but neither
    /// the look of the last row and the first or last column, nor banded columns. Word writes these switches once more
    /// as a number, for versions which read only that one.
    /// </summary>
    private const string TABLE_LOOK = "0420";

    /// <summary>
    /// Converts a table.
    /// </summary>
    /// <remarks>
    /// A header row repeats on every page the table covers. Whether it looks different from the
    /// other rows is up to the table style.
    /// </remarks>
    /// <param name="table">The table.</param>
    /// <param name="blocks">Converts the blocks of the cells.</param>
    /// <returns>The table of the document.</returns>
    public W.Table TableOf(Table table, MarkdownWordConverter blocks)
    {
        var rows = table.OfType<TableRow>().ToList();
        var columns = Math.Max(1, rows.Select(row => row.Count).DefaultIfEmpty(0).Max());
        var result = new W.Table(
            new W.TableProperties
            {
                TableStyle = new W.TableStyle { Val = styles.Table },
                TableWidth = new W.TableWidth { Width = WordNumbers.Write(FULL_TABLE_WIDTH), Type = W.TableWidthUnitValues.Pct },
                TableLook = new W.TableLook { Val = TABLE_LOOK, FirstRow = true, LastRow = false, FirstColumn = false, LastColumn = false, NoHorizontalBand = false, NoVerticalBand = true },
            },
            new W.TableGrid(Enumerable.Range(0, columns).Select(_ => new W.GridColumn { Width = WordNumbers.Write(GRID_WIDTH / columns) })));

        foreach (var row in rows)
        {
            var tableRow = new W.TableRow();
            if (row.IsHeader)
                tableRow.Append(new W.TableRowProperties(new W.TableHeader()));

            var cells = row.OfType<TableCell>().ToList();
            for (var column = 0; column < columns; column++)
                tableRow.Append(CellOf(column < cells.Count ? cells[column] : null, AlignmentOf(table, column), columns, blocks));

            result.Append(tableRow);
        }

        return result;
    }

    /// <summary>
    /// Converts a cell of a table; a row with fewer cells than the table has columns gets empty ones.
    /// </summary>
    private static W.TableCell CellOf(TableCell? cell, W.JustificationValues? alignment, int columns, MarkdownWordConverter blocks)
    {
        var content = new List<OpenXmlElement>();
        if (cell is not null)
            foreach (var block in cell)
                blocks.AddBlock(block, content);

        // Word wants a cell to end with a paragraph, as it does the whole document:
        MarkdownWordConverter.EndWithParagraph(content);
        if (alignment is { } justification)
            foreach (var paragraph in content.OfType<W.Paragraph>())
                (paragraph.ParagraphProperties ??= new W.ParagraphProperties()).Justification = new W.Justification { Val = justification };

        var tableCell = new W.TableCell(new W.TableCellProperties
        {
            TableCellWidth = new W.TableCellWidth { Width = WordNumbers.Write(FULL_TABLE_WIDTH / columns), Type = W.TableWidthUnitValues.Pct },
        });

        tableCell.Append(content);
        return tableCell;
    }

    /// <summary>
    /// The alignment of a column, as the line below the header of the table states it; null for the
    /// left, where the template aligns text anyway.
    /// </summary>
    private static W.JustificationValues? AlignmentOf(Table table, int column)
    {
        if (column >= table.ColumnDefinitions.Count)
            return null;

        return table.ColumnDefinitions[column].Alignment switch
        {
            TableColumnAlign.Center => W.JustificationValues.Center,
            TableColumnAlign.Right => W.JustificationValues.Right,

            _ => null,
        };
    }
}