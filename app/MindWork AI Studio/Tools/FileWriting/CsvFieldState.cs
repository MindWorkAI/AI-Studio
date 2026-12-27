namespace AIStudio.Tools.FileWriting;

/// <summary>
/// Where in a field a CSV or TSV text stands, for one separator, see CsvTextEnd.
/// </summary>
internal enum CsvFieldState
{
    /// <summary>
    /// Before the first character of a field.
    /// </summary>
    AT_START,

    /// <summary>
    /// Inside of a field, where a quote is a character like any other.
    /// </summary>
    UNQUOTED,

    /// <summary>
    /// Between the quotes of a field, where separators and line breaks belong to the field.
    /// </summary>
    QUOTED,

    /// <summary>
    /// Right after a quote inside of a quoted field: it closes the field, unless another quote follows.
    /// </summary>
    AFTER_QUOTE,
}