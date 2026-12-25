namespace AIStudio.Tools.Tables;

/// <summary>
/// Why something cannot stand in a cell, see TableCells.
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
    /// The column holds formulas, and the text is none.
    /// </summary>
    NOT_A_FORMULA,

    /// <summary>
    /// The column holds texts, and what came for the cell is none, such as a number in JSON.
    /// </summary>
    NOT_A_TEXT,

    /// <summary>
    /// The text holds a character which no program shows, and which an Excel file cannot carry.
    /// </summary>
    CONTROL_CHARACTER,

    /// <summary>
    /// The number has more digits than an Excel file keeps.
    /// </summary>
    TOO_MANY_DIGITS,

    /// <summary>
    /// The number is larger, or closer to zero, than an Excel file can hold.
    /// </summary>
    NUMBER_OUT_OF_RANGE,

    /// <summary>
    /// The day lies before the first one which every spreadsheet knows.
    /// </summary>
    DATE_TOO_EARLY,

    /// <summary>
    /// The text is longer than a cell of an Excel file.
    /// </summary>
    TEXT_TOO_LONG,
}