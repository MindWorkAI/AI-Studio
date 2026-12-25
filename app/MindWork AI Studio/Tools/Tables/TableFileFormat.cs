namespace AIStudio.Tools.Tables;

/// <summary>
/// The kinds of files which hold a table, see TableFileFormatExtensions.
/// </summary>
internal enum TableFileFormat
{
    /// <summary>
    /// None which AI Studio writes.
    /// </summary>
    NONE,

    /// <summary>
    /// A text whose columns are separated by commas or semicolons.
    /// </summary>
    CSV,

    /// <summary>
    /// A text whose columns are separated by tabs.
    /// </summary>
    TSV,

    /// <summary>
    /// An Excel file.
    /// </summary>
    XLSX,
}