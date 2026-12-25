namespace AIStudio.Tools.Tables;

/// <summary>
/// Why a text cannot stand in a cell, see TableCells.
/// </summary>
internal enum TableCellIssue
{
    /// <summary>
    /// The text can stand in the cell.
    /// </summary>
    NONE,

    /// <summary>
    /// The column holds numbers, and the text is none.
    /// </summary>
    NOT_A_NUMBER,

    /// <summary>
    /// The column holds dates, and the text is none.
    /// </summary>
    NOT_A_DATE,

    /// <summary>
    /// The column holds true or false, and the text is neither.
    /// </summary>
    NOT_A_BOOLEAN,

    /// <summary>
    /// The text holds a character which no program shows, and which an Excel file cannot carry.
    /// </summary>
    CONTROL_CHARACTER,
}