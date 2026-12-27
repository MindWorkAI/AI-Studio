namespace AIStudio.Tools.Rust;

/// <summary>
/// What a cell holds which goes to the runtime or comes from it, see SpreadsheetCell.
/// </summary>
public enum SpreadsheetCellKind
{
    /// <summary>
    /// Nothing.
    /// </summary>
    EMPTY,

    /// <summary>
    /// A number, or a date as the number of its day.
    /// </summary>
    NUMBER,

    /// <summary>
    /// A text, which may be empty as the result of a formula.
    /// </summary>
    TEXT,

    /// <summary>
    /// True or false.
    /// </summary>
    BOOLEAN,

    /// <summary>
    /// A formula in the notation of Excel in English, with its equals sign.
    /// </summary>
    FORMULA,
}