namespace AIStudio.Tools;

/// <summary>
/// The file formats a chat message can be exported to.
/// </summary>
public enum FileExportFormat
{
    NONE,
    UNKNOWN,

    MICROSOFT_WORD,
    OPEN_DOCUMENT_TEXT,
    LATEX,
    MARKDOWN,
    HTML,

    /// <summary>
    /// An Excel file, which only a stored result of a tool becomes, see StoredResultExport.
    /// </summary>
    MICROSOFT_EXCEL,
    CSV,
    TSV,

    /// <summary>
    /// Code in any language, one code block of an answer. Its language says how the file is named,
    /// see SourceCodeLanguage.
    /// </summary>
    SOURCE_CODE,
}