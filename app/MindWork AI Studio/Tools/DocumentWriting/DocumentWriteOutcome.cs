namespace AIStudio.Tools.DocumentWriting;

/// <summary>
/// How writing a document ended.
/// </summary>
internal enum DocumentWriteOutcome
{
    /// <summary>
    /// The document is written.
    /// </summary>
    WRITTEN,

    /// <summary>
    /// Pandoc could not convert the text, or was stopped. The log tells why.
    /// </summary>
    CONVERSION_FAILED,

    /// <summary>
    /// Nothing was written, because the template changed meanwhile, e.g., because Word saved it.
    /// </summary>
    TEMPLATE_CHANGED_MEANWHILE,
}