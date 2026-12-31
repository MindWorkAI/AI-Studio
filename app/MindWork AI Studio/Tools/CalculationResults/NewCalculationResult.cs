using AIStudio.Tools.Mathematics;
using AIStudio.Tools.Tables;

namespace AIStudio.Tools.CalculationResults;

/// <summary>
/// A calculation result which a tool wants to store, see CalculationResultStore.StoreAsync. For a table, see OfTable.
/// </summary>
/// <param name="ToolCallId">The ID of the tool call which computed the result.</param>
/// <param name="ToolId">The ID of the tool.</param>
/// <param name="Operation">The operation of the tool, as the model names it.</param>
/// <param name="Name">What the result is to the call, which may store several results, e.g., the factors of a matrix.</param>
/// <param name="Kind">What the result is.</param>
/// <param name="RowCount">How many rows it has, for a vector how many entries.</param>
/// <param name="ColumnCount">How many columns it has, for a vector 1.</param>
/// <param name="Digits">How many significant digits every decimal has for certain; null for a result without decimals.</param>
/// <param name="Condition">Where the result holds, in the syntax of the Mathematics tools; null when it holds everywhere, or when nothing is known about it.</param>
/// <param name="Verification">How far the result was checked, those it was computed from included. One which failed its check is never stored.</param>
/// <param name="Rows">The rows. Each is written before the next one is asked for.</param>
public sealed record NewCalculationResult(string ToolCallId, string ToolId, string Operation, string Name, CalculationResultKind Kind, int RowCount, int ColumnCount, int? Digits, string? Condition, SymbolicVerification Verification, IEnumerable<CalculationResultRow> Rows)
{
    /// <summary>
    /// By how much each decimal may be off at most, for a result which was only computed numerically, see CalculationResultHeader.Error.
    /// </summary>
    public double? Error { get; init; }

    /// <summary>
    /// The columns of a table; null for any other result.
    /// </summary>
    internal IReadOnlyList<TableColumn>? Columns { get; private init; }

    /// <summary>
    /// How many rows the table has altogether, when only the first ones are stored; null when all of them are.
    /// </summary>
    internal int? FullRowCount { get; private init; }

    /// <summary>
    /// A table, of which the first CalculationResultLimits.MAX_TABLE_ROWS rows are stored.
    /// </summary>
    /// <remarks>
    /// The cells of a tool come as TableCells reads them, a number with a point before its decimals and a day like
    /// 2026-12-25; a missing value is null or an empty text. A number which a computation could not find, such as NaN, is a
    /// missing value as well. Texts which somebody else wrote, such as the model, are checked before: a cell which its column
    /// cannot hold is a mistake of the caller, and the rows then throw an InvalidOperationException while they are written.
    /// </remarks>
    /// <param name="toolCallId">The ID of the tool call which computed the table.</param>
    /// <param name="toolId">The ID of the tool.</param>
    /// <param name="operation">The operation of the tool, as the model names it.</param>
    /// <param name="name">What the table is to the call, which may store several results.</param>
    /// <param name="columns">The columns, none of which holds formulas.</param>
    /// <param name="rowCount">How many rows there are altogether.</param>
    /// <param name="verification">How far the values were checked.</param>
    /// <param name="rows">The rows. Each is written before the next one is asked for, and none behind the last one which is stored.</param>
    internal static NewCalculationResult OfTable(string toolCallId, string toolId, string operation, string name, IReadOnlyList<TableColumn> columns, int rowCount, SymbolicVerification verification, IEnumerable<IReadOnlyList<string?>> rows)
    {
        var storedRowCount = Math.Min(rowCount, CalculationResultLimits.MAX_TABLE_ROWS);
        return new(toolCallId, toolId, operation, name, CalculationResultKind.TABLE, storedRowCount, columns.Count, null, null, verification, rows.Take(storedRowCount).Select(ToRow))
        {
            Columns = columns,
            FullRowCount = rowCount > storedRowCount ? rowCount : null,
        };

        CalculationResultRow ToRow(IReadOnlyList<string?> cells) => cells.Count == columns.Count
            ? new() { Cells = [..cells.Select((cell, column) => ReadCell(columns[column], cell))] }
            : throw new InvalidOperationException($"A row of a table has {cells.Count} cells, but the table has {columns.Count} columns.");
    }

    private static string? ReadCell(TableColumn column, string? text)
    {
        if (string.IsNullOrEmpty(text))
            return null;

        return TableCells.TryRead(column.Type, text, out var cell, out var issue)
            ? cell
            : throw new InvalidOperationException($"A cell of a table does not fit its column of the type {column.Type}: {issue}.");
    }
}