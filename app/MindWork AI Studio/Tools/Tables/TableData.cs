namespace AIStudio.Tools.Tables;

/// <summary>
/// A table whose cells fit the types of their columns, ready to be written into a file.
/// </summary>
/// <param name="Columns">The columns, at least one.</param>
/// <param name="Rows">The rows below the header, each with one cell for every column, in the form TableCells gives them.</param>
internal sealed record TableData(IReadOnlyList<TableColumn> Columns, IReadOnlyList<IReadOnlyList<string>> Rows)
{
    /// <summary>
    /// The values which the formulas of the table use by their names.
    /// </summary>
    public IReadOnlyList<TableInput> Inputs { get; init; } = [];

    /// <summary>
    /// How many formulas the table holds.
    /// </summary>
    public int CountFormulas() => this.Rows.Sum(row => row.Where((cell, index) => TableCells.IsFormula(this.Columns[index].Type, cell)).Count());

    /// <summary>
    /// How many texts of the table look like a formula but stay texts, since they stand in a column of texts.
    /// </summary>
    public int CountTextsLikeFormulas() => this.Rows.Sum(row => row.Where((cell, index) => this.Columns[index].Type is TableColumnType.TEXT && cell.StartsWith('=')).Count());
}