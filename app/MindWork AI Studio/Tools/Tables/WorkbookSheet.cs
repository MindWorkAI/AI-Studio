namespace AIStudio.Tools.Tables;

/// <summary>
/// A sheet of an Excel file: a header, and the rows below it.
/// </summary>
/// <param name="Name">Its name, see WorkbookSheetName.</param>
/// <param name="Rows">What stands on it.</param>
internal sealed record WorkbookSheet(string Name, ITableRows Rows)
{
    /// <summary>
    /// How many rows tell how wide a column has to be. All of them, unless reading them twice takes too long.
    /// </summary>
    public int MeasuredRowCount { get; init; } = int.MaxValue;
}