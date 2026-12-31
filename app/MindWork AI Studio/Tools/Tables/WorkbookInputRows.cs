namespace AIStudio.Tools.Tables;

/// <summary>
/// The input values of a table, one below the other: their names in column A, the values in column B.
/// </summary>
/// <param name="texts">The texts of the sheet.</param>
/// <param name="computed">The table.</param>
internal sealed class WorkbookInputRows(WorkbookInputSheet texts, ComputedTable computed) : ITableRows
{
    /// <inheritdoc />
    public IReadOnlyList<TableColumn> Columns { get; } = [new(texts.NameHeader, TableColumnType.TEXT), new(texts.ValueHeader, TableColumnType.TEXT)];

    /// <inheritdoc />
    public int RowCount => computed.Table.Inputs.Count;

    /// <inheritdoc />
    public IEnumerable<IReadOnlyList<TableCell>> ReadRows(CancellationToken token) =>
        computed.Table.Inputs.Zip(computed.InputNames, IReadOnlyList<TableCell> (input, name) => [new(TableColumnType.TEXT, name), new(input.Type, input.Value, Format: input.Format)]);
}