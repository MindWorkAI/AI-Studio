using System.Diagnostics;
using System.Globalization;

using AIStudio.Tools.Rust;

namespace AIStudio.Tools.Tables;

/// <summary>
/// Hands a table with formulas to the runtime, which computes them, see RustService.ComputeFormulasAsync.
/// </summary>
internal static class TableFormulas
{
    /// <summary>
    /// Builds the request for a table.
    /// </summary>
    /// <param name="table">The table. An Excel file has to be able to hold its cells, see WorkbookCells: a formula reads them as Excel does.</param>
    /// <param name="usesDecimalComma">Whether the user writes numbers with a decimal comma.</param>
    public static ComputeFormulasRequest CreateRequest(TableData table, bool usesDecimalComma) => new(
        [[..table.Columns.Select(column => SpreadsheetCell.OfText(column.Name))], ..table.Rows.Select(row => (IReadOnlyList<SpreadsheetCell>)[..row.Select((cell, index) => ToSpreadsheetCell(table.Columns[index].Type, cell))])],
        [..table.Inputs.Select(input => new SpreadsheetInput(input.Name, ToSpreadsheetCell(input.Type, input.Value)))],
        usesDecimalComma);

    private static SpreadsheetCell ToSpreadsheetCell(TableColumnType type, string cell) => type switch
    {
        _ when cell.Length == 0 => SpreadsheetCell.EMPTY,
        _ when TableCells.IsFormula(type, cell) => SpreadsheetCell.OfFormula(TableCells.WithLineBreaksOfSpreadsheets(cell)),
        TableColumnType.NUMBER => SpreadsheetCell.Of(double.Parse(cell, NumberStyles.Float, CultureInfo.InvariantCulture)),
        TableColumnType.DATE => SpreadsheetCell.Of(WorkbookCells.DayNumberOf(cell)),
        TableColumnType.BOOLEAN => SpreadsheetCell.Of(cell is TableCells.TRUE_TEXT),
        TableColumnType.TEXT => SpreadsheetCell.OfText(TableCells.WithLineBreaksOfSpreadsheets(cell)),
        _ => throw new UnreachableException($"A cell of the type {type} is neither empty nor a formula."),
    };
}