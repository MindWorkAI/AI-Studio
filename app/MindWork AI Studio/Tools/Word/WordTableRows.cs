using DocumentFormat.OpenXml;

using W = DocumentFormat.OpenXml.Wordprocessing;

namespace AIStudio.Tools.Word;

/// <summary>
/// Writes the rows of a region of aligned columns into a table of the template, one copy of its pattern row for each.
/// </summary>
/// <remarks>
/// Some templates hold a table whose rows take entries side by side, e.g., entries with notes beside them, and show a
/// few rows of samples, maybe with a row which hints at more with "…". The rows at the top of the table which the
/// analysis keeps stay as they are, e.g., a row which names the columns, and so do the rows at its end which the analysis
/// keeps, e.g., a row with a sum. The row below those at the top is the pattern: each row of the content becomes a copy
/// of it, with the properties of the row and of its cells, and the text of each cell takes the style of the sample in
/// that cell. The copies go between the rows which stay, and every other row goes. Unlike the columns of a section, see WordAlignedColumns,
/// the table keeps everything of its own formatting, its borders and widths above all.
/// </remarks>
internal static class WordTableRows
{
    /// <summary>
    /// Returns the cells of a row, those in content controls included.
    /// </summary>
    /// <param name="row">The row.</param>
    public static IEnumerable<OpenXmlElement> CellsOf(W.TableRow row) => row.ChildElements.Where(element => element is W.TableCell or W.SdtCell);

    /// <summary>
    /// Determines whether a row has one cell for each column of the grid, none of them merged with another, so that a
    /// copy of it can take the cells of a row of the content.
    /// </summary>
    /// <param name="row">The row.</param>
    /// <param name="columns">How many columns the grid of its table has.</param>
    public static bool IsUniform(W.TableRow row, int columns)
    {
        var properties = row.TableRowProperties;
        if (properties?.GetFirstChild<W.GridBefore>()?.Val?.Value is > 0 || properties?.GetFirstChild<W.GridAfter>()?.Val?.Value is > 0)
            return false;

        var cells = CellsOf(row).ToList();
        return cells.Count == columns && cells.All(element => element is W.TableCell { TableCellProperties: var cellProperties } && cellProperties?.GridSpan?.Val?.Value is null or 1 && cellProperties?.VerticalMerge is null && cellProperties?.HorizontalMerge is null);
    }

    /// <summary>
    /// Returns the widths of the columns of a table, from its grid.
    /// </summary>
    /// <param name="table">The table.</param>
    /// <returns>The width of each column, in twentieths of a point, from left to right; 0 for a column without one.</returns>
    public static List<int> ColumnWidthsOf(W.Table table) => table.GetFirstChild<W.TableGrid>()?.Elements<W.GridColumn>().Select(column => WordNumbers.Read(column.Width?.Value) ?? 0).ToList() ?? [];

    /// <summary>
    /// Returns the row of a table which each row of the content copies: the one right below the rows which stay at the top.
    /// </summary>
    /// <param name="table">The table.</param>
    /// <param name="keptRows">How many rows at the top of the table stay as they are.</param>
    /// <param name="keptLastRows">How many rows at the end of the table stay as they are; none of them is the pattern.</param>
    /// <returns>The row; null when there is none, or when it merges or leaves out cells.</returns>
    public static W.TableRow? PatternOf(W.Table table, int keptRows, int keptLastRows)
    {
        var rows = table.Elements<W.TableRow>().ToList();
        return keptRows >= 0 && keptLastRows >= 0 && keptRows < rows.Count - keptLastRows && IsUniform(rows[keptRows], ColumnWidthsOf(table).Count) ? rows[keptRows] : null;
    }

    /// <summary>
    /// Returns the width in which the text of each cell of the pattern row runs: what the cell states, or else the
    /// width of its column.
    /// </summary>
    /// <param name="table">The table.</param>
    /// <param name="pattern">The pattern row, see PatternOf.</param>
    /// <returns>The width of each cell, in twentieths of a point, from left to right.</returns>
    public static List<int> CellWidthsOf(W.Table table, W.TableRow pattern)
    {
        var columns = ColumnWidthsOf(table);
        return pattern.Elements<W.TableCell>().Select((cell, index) => cell.TableCellProperties?.TableCellWidth is { } width && (width.Type is null || width.Type.Value == W.TableWidthUnitValues.Dxa) && WordNumbers.Read(width.Width?.Value) is { } stated and > 0 ? stated : columns[index]).ToList();
    }

    /// <summary>
    /// Returns the style of the sample in each cell of the pattern row: that of its first paragraph.
    /// </summary>
    /// <param name="pattern">The pattern row, see PatternOf.</param>
    /// <returns>The ID of the style of each cell, from left to right; null for the default style.</returns>
    public static List<string?> StylesOf(W.TableRow pattern) => pattern.Elements<W.TableCell>().Select(cell => cell.Elements<W.Paragraph>().FirstOrDefault()?.ParagraphProperties?.ParagraphStyleId?.Val?.Value).ToList();

    /// <summary>
    /// Builds the table with the rows of the content: a copy of the table with the rows which stay, and a copy of the
    /// pattern row for each row of the content, between the rows which stay at the top and those which stay at the end.
    /// </summary>
    /// <remarks>
    /// The copy leaves out the marks of ranges, such as bookmarks: WordRegions.Replace keeps those of the table around
    /// the new one. A row whose height is exact grows with its text instead, since the content may need more lines than
    /// the sample.
    /// </remarks>
    /// <param name="table">The table of the template.</param>
    /// <param name="keptRows">How many rows at its top stay as they are; the row below them is the pattern, see PatternOf.</param>
    /// <param name="keptLastRows">How many rows at its end stay as they are, below the rows of the content, e.g., a row with a sum.</param>
    /// <param name="rows">The content of each cell of each row, every row with a cell for each column; each content ends with a paragraph.</param>
    /// <returns>The table; null when neither a row stays nor the content has one.</returns>
    public static W.Table? TableOf(W.Table table, int keptRows, int keptLastRows, IReadOnlyList<IReadOnlyList<List<OpenXmlElement>>> rows)
    {
        if (PatternOf(table, keptRows, keptLastRows) is not { } pattern)
            throw new ArgumentException("The table has no row which the rows of the content can copy.", nameof(table));

        if (keptRows is 0 && keptLastRows is 0 && rows.Count is 0)
            return null;

        var copy = (W.Table)table.CloneNode(true);
        var copiedRows = copy.Elements<W.TableRow>().ToList();
        var kept = copiedRows.Take(keptRows).ToHashSet();
        var keptAtTheEnd = copiedRows.TakeLast(keptLastRows).ToList();
        kept.UnionWith(keptAtTheEnd);
        foreach (var child in copy.ChildElements.Where(child => child is not (W.TableProperties or W.TableGrid) && !kept.Contains(child)).ToList())
            child.Remove();

        foreach (var cells in rows)
        {
            var row = RowOf(pattern, cells);
            if (keptAtTheEnd.Count > 0)
                keptAtTheEnd[0].InsertBeforeSelf(row);
            else
                copy.Append(row);
        }

        foreach (var mark in copy.Descendants().Where(WordParagraphText.MarksRange).ToList())
            mark.Remove();

        return copy;
    }

    /// <summary>
    /// Builds a row of the content as a copy of the pattern row, with the properties of the row and its cells, but
    /// neither its content nor the IDs Word gave it.
    /// </summary>
    private static W.TableRow RowOf(W.TableRow pattern, IReadOnlyList<List<OpenXmlElement>> cells)
    {
        var row = new W.TableRow();
        if (pattern.TablePropertyExceptions is { } exceptions)
            row.Append(exceptions.CloneNode(true));

        if (pattern.TableRowProperties is { } patternProperties)
        {
            var properties = (W.TableRowProperties)patternProperties.CloneNode(true);
            PrepareCopy(properties);
            row.Append(properties);
        }

        var patternCells = pattern.Elements<W.TableCell>().ToList();
        for (var index = 0; index < patternCells.Count && index < cells.Count; index++)
        {
            var cell = new W.TableCell();
            if (patternCells[index].TableCellProperties is { } patternCellProperties)
            {
                var cellProperties = (W.TableCellProperties)patternCellProperties.CloneNode(true);
                RemoveRevisions(cellProperties);
                cell.Append(cellProperties);
            }

            cell.Append(cells[index]);
            row.Append(cell);
        }

        return row;
    }

    /// <summary>
    /// Prepares the properties of a copy of a row: without what tracks a change, and with a height which grows with
    /// its text instead of an exact one, since the content may need more lines than the sample.
    /// </summary>
    internal static void PrepareCopy(W.TableRowProperties properties)
    {
        RemoveRevisions(properties);
        foreach (var height in properties.Elements<W.TableRowHeight>().Where(height => height.HeightType?.Value == W.HeightRuleValues.Exact))
            height.HeightType = W.HeightRuleValues.AtLeast;
    }

    /// <summary>
    /// Removes what tracks a change of a row or a cell: every copy of the row would otherwise show as inserted or
    /// deleted by somebody else.
    /// </summary>
    internal static void RemoveRevisions(OpenXmlElement properties)
    {
        foreach (var revision in properties.ChildElements.Where(child => child is W.Inserted or W.Deleted or W.TableRowPropertiesChange or W.TableCellPropertiesChange or W.CellInsertion or W.CellDeletion or W.CellMerge).ToList())
            revision.Remove();
    }
}