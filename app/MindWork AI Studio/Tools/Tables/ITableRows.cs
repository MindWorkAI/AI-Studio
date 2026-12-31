namespace AIStudio.Tools.Tables;

/// <summary>
/// A table which gives its rows one after the other, so that a file comes about without all of them being in memory.
/// </summary>
/// <remarks>
/// The files of TableTextFormat and WorkbookWriter come from here, whether the rows stand in memory, see ComputedTable, or
/// in a file which may be far larger.
/// </remarks>
internal interface ITableRows
{
    /// <summary>
    /// The columns, at least one.
    /// </summary>
    public IReadOnlyList<TableColumn> Columns { get; }

    /// <summary>
    /// How many rows there are below the header.
    /// </summary>
    public int RowCount { get; }

    /// <summary>
    /// Gives the rows below the header, each with one cell for every column. A cell may have another type than its column.
    /// </summary>
    /// <remarks>
    /// Each call begins with the first row again: an Excel file has the widths of the columns in front of the cells, so its
    /// writer looks at the rows twice.
    /// </remarks>
    /// <param name="token">The cancellation token.</param>
    public IEnumerable<IReadOnlyList<TableCell>> ReadRows(CancellationToken token);
}