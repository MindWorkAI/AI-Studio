namespace AIStudio.Tools.Tables;

/// <summary>
/// What the cells of a column hold.
/// </summary>
internal enum TableColumnType
{
    /// <summary>
    /// Any text, which counts exactly as it is: neither an ID with leading zeros nor a formula turns into something else.
    /// </summary>
    TEXT,

    /// <summary>
    /// A number, which a spreadsheet can compute with.
    /// </summary>
    NUMBER,

    /// <summary>
    /// A day, without a time.
    /// </summary>
    DATE,

    /// <summary>
    /// True or false.
    /// </summary>
    BOOLEAN,
}