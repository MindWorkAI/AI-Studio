namespace AIStudio.Tools.Tables;

/// <summary>
/// A table whose cells fit the types of their columns, ready to be written into a file.
/// </summary>
/// <param name="Columns">The columns, at least one.</param>
/// <param name="Rows">The rows below the header, each with one cell for every column, in the form TableCells gives them.</param>
internal sealed record TableData(IReadOnlyList<TableColumn> Columns, IReadOnlyList<IReadOnlyList<string>> Rows);