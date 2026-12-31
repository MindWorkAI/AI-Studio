namespace AIStudio.Tools.ToolCallingSystem.ToolCallingImplementations.ScientificLiterature;

/// <summary>
/// Why AI Studio has no full text of a paper which its database knows.
/// </summary>
public enum FullTextMissingReason
{
    /// <summary>
    /// The database hands out no full text, such as that of a paper which its authors withdrew.
    /// </summary>
    NOT_OFFERED,

    /// <summary>
    /// The paper comes only as a document, such as a PDF file, and the settings allow reading none.
    /// </summary>
    DOCUMENTS_SWITCHED_OFF,

    /// <summary>
    /// The document is larger than the settings allow.
    /// </summary>
    TOO_LARGE,
}