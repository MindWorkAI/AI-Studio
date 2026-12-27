namespace AIStudio.Tools.Word;

/// <summary>
/// How an export into a Word template which it should fill ended.
/// </summary>
public enum WordFillOutcome
{
    /// <summary>
    /// The document was written, with the template filled.
    /// </summary>
    FILLED,

    /// <summary>
    /// The document was written without filling the template, because the file no longer fits its analysis, e.g.,
    /// because somebody changed the template since.
    /// </summary>
    TEMPLATE_DIFFERS_FROM_ANALYSIS,

    /// <summary>
    /// The document was written without filling the template, because the content would go where AI Studio cannot
    /// write, e.g., into columns which share their section with other text.
    /// </summary>
    TEMPLATE_NOT_SUPPORTED,

    /// <summary>
    /// Nothing was written, because the template changed while AI Studio wrote the document, e.g., because Word saved it.
    /// </summary>
    TEMPLATE_CHANGED_MEANWHILE,
}