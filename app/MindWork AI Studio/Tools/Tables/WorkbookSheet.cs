namespace AIStudio.Tools.Tables;

/// <summary>
/// A sheet of an Excel file: a header, and the rows below it.
/// </summary>
/// <param name="Name">Its name, see WorkbookSheetName.</param>
/// <param name="Headers">The names of its columns.</param>
/// <param name="RowCount">How many rows it has below the header.</param>
/// <param name="TextColumns">The indexes of the columns with texts, which may look like a number.</param>
/// <param name="CellAt">Tells a cell by the indexes of its row and of its column, both counted from 0 below the header.</param>
internal sealed record WorkbookSheet(string Name, IReadOnlyList<string> Headers, int RowCount, IReadOnlyList<int> TextColumns, Func<int, int, TableCell> CellAt)
{
    /// <summary>
    /// The sheet with the table.
    /// </summary>
    /// <param name="name">The name of the sheet.</param>
    /// <param name="computed">The table.</param>
    public static WorkbookSheet OfTable(string name, ComputedTable computed)
    {
        var table = computed.Table;
        return new(
            name,
            [..table.Columns.Select(column => column.Name)],
            table.Rows.Count,
            [..Enumerable.Range(0, table.Columns.Count).Where(index => table.Columns[index].Type is TableColumnType.TEXT)],
            computed.CellAt);
    }

    /// <summary>
    /// The sheet with the input values of the table, one below the other: their names in column A, the values in column B.
    /// </summary>
    /// <param name="texts">The texts of the sheet.</param>
    /// <param name="computed">The table.</param>
    public static WorkbookSheet OfInputs(WorkbookInputSheet texts, ComputedTable computed)
    {
        var inputs = computed.Table.Inputs;
        return new(
            texts.Name,
            [texts.NameHeader, texts.ValueHeader],
            inputs.Count,
            [0, 1],
            (rowIndex, columnIndex) => columnIndex == 0 ? new(TableColumnType.TEXT, computed.InputNames[rowIndex]) : new(inputs[rowIndex].Type, inputs[rowIndex].Value, Format: inputs[rowIndex].Format));
    }
}