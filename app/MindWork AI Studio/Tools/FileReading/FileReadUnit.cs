namespace AIStudio.Tools.FileReading;

/// <summary>
/// What the units of a part of a file count, which depends on its format, as the runtime names them.
/// </summary>
public enum FileReadUnit
{
    /// <summary>
    /// A unit this version does not know, e.g. from a newer runtime.
    /// </summary>
    UNKNOWN,

    /// <summary>
    /// The lines of a text, such as a CSV file or source code.
    /// </summary>
    LINE,

    /// <summary>
    /// The pages of a PDF file or of a OneNote section.
    /// </summary>
    PAGE,

    /// <summary>
    /// The pages of a document such as a Word file, which the runtime estimates: the layout of a page depends on the
    /// program which shows the document.
    /// </summary>
    ESTIMATED_PAGE,

    /// <summary>
    /// The slides of a presentation.
    /// </summary>
    SLIDE,

    /// <summary>
    /// The rows of a sheet of a workbook, numbered as the spreadsheet program numbers them.
    /// </summary>
    ROW,

    /// <summary>
    /// A file without units, such as a web page, where a part can only start behind a number of characters.
    /// </summary>
    CHARACTER,
}