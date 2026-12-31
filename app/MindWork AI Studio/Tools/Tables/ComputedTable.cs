using System.Text.RegularExpressions;

using AIStudio.Tools.Rust;

namespace AIStudio.Tools.Tables;

/// <summary>
/// A table together with the results of its formulas.
/// </summary>
/// <remarks>
/// Every formula has its result. A file with a formula alone would be complete only for a program which computes: any
/// other one, such as our own reader, would find an empty cell.
/// </remarks>
internal sealed partial class ComputedTable : ITableRows
{
    private readonly Dictionary<SpreadsheetPosition, FormulaResult> results;

    /// <summary>
    /// Creates the table from what the runtime computed.
    /// </summary>
    /// <param name="table">The table.</param>
    /// <param name="results">One result for each of its formulas.</param>
    /// <param name="inputNames">The names of its input values as the formulas in the file use them, in the order of the inputs.</param>
    /// <exception cref="ArgumentException">A formula has no result, or an input value no name.</exception>
    public ComputedTable(TableData table, IReadOnlyList<FormulaResult> results, IReadOnlyList<string> inputNames)
    {
        this.Table = table;
        this.InputNames = inputNames;
        this.results = results.Where(result => result.Value.IsValue && result.Formula.Length > 0).ToDictionary(result => result.Cell);
        if (this.results.Count != table.CountFormulas() || inputNames.Count != table.Inputs.Count)
            throw new ArgumentException($"The table has {table.CountFormulas()} formulas and {table.Inputs.Count} input values, but {this.results.Count} results and {inputNames.Count} names.");
    }

    /// <summary>
    /// The table, with its formulas as they were written.
    /// </summary>
    public TableData Table { get; }

    /// <summary>
    /// The names of the input values as the formulas in the file use them, in the order of the inputs.
    /// </summary>
    public IReadOnlyList<string> InputNames { get; }

    /// <summary>
    /// The results of the formulas, row by row.
    /// </summary>
    public IEnumerable<FormulaResult> Results => this.results.Values.OrderBy(result => result.Cell.Row).ThenBy(result => result.Cell.Column);

    /// <inheritdoc />
    public IReadOnlyList<TableColumn> Columns => this.Table.Columns;

    /// <inheritdoc />
    public int RowCount => this.Table.Rows.Count;

    /// <summary>
    /// A table which has nothing to compute.
    /// </summary>
    /// <param name="table">The table, which holds neither formulas nor input values.</param>
    public static ComputedTable WithoutFormulas(TableData table) => new(table, [], []);

    /// <summary>
    /// What stands in a cell.
    /// </summary>
    /// <remarks>
    /// The type of a column decides how the number of a day looks, and nothing else about the result of a formula: many
    /// formulas in a column of numbers have an empty text as their result, such as =IF(C2=0,"",B2/C2).
    /// </remarks>
    /// <param name="rowIndex">The index of the row, counted from 0 below the header.</param>
    /// <param name="columnIndex">The index of the column, counted from 0.</param>
    /// <exception cref="InvalidOperationException">The cell holds a formula without a result.</exception>
    public TableCell CellAt(int rowIndex, int columnIndex)
    {
        var (_, type, format) = this.Table.Columns[columnIndex];
        var cell = this.Table.Rows[rowIndex][columnIndex];
        if (!TableCells.IsFormula(type, cell))
            return new(type, cell, Format: format);

        var position = new SpreadsheetPosition(rowIndex + 2, columnIndex + 1);
        if (!this.results.TryGetValue(position, out var result))
            throw new InvalidOperationException($"The formula in the cell {position.Name} has no result.");

        return result.Value switch
        {
            { Number: { } number } when type is TableColumnType.DATE && WorkbookCells.FindDate(number) is { } date => new(TableColumnType.DATE, date, result),
            { Number: { } number } => new(TableColumnType.NUMBER, WorkbookCells.RoundedTextOf(number), result, format),
            { Boolean: { } boolean } => new(TableColumnType.BOOLEAN, boolean ? TableCells.TRUE_TEXT : TableCells.FALSE_TEXT, result),
            _ => new(TableColumnType.TEXT, result.Value.Text ?? string.Empty, result),
        };
    }

    /// <inheritdoc />
    public IEnumerable<IReadOnlyList<TableCell>> ReadRows(CancellationToken token)
    {
        for (var rowIndex = 0; rowIndex < this.RowCount; rowIndex++)
        {
            token.ThrowIfCancellationRequested();
            var row = new TableCell[this.Columns.Count];
            for (var columnIndex = 0; columnIndex < row.Length; columnIndex++)
                row[columnIndex] = this.CellAt(rowIndex, columnIndex);

            yield return row;
        }
    }

    /// <summary>
    /// Names the input values which no formula uses: the user would change them in the file, and nothing would happen.
    /// </summary>
    public IReadOnlyList<string> FindUnusedInputs()
    {
        if (this.InputNames.Count == 0)
            return [];

        // A name within a quoted text is none:
        var usedNames = this.results.Values.SelectMany(result => Name().Matches(QuotedText().Replace(result.Formula, " ")).Select(match => match.Value)).ToHashSet(StringComparer.OrdinalIgnoreCase);
        return [..this.InputNames.Where(name => !usedNames.Contains(name))];
    }

    [GeneratedRegex("\"[^\"]*\"")]
    private static partial Regex QuotedText();

    [GeneratedRegex(@"[\p{L}_][\p{L}\p{M}\p{N}_.]*", RegexOptions.CultureInvariant)]
    private static partial Regex Name();
}