namespace AIStudio.Tools.Word;

/// <summary>
/// How Word shows a placeholder which AI Studio makes itself, see WordGeneratedPlaceholders.
/// </summary>
internal enum WordGeneratedForm
{
    /// <summary>
    /// Paragraphs of their own, e.g., a table of contents: the placeholder stands alone in a paragraph of the body.
    /// </summary>
    PARAGRAPH,

    /// <summary>
    /// A field within a sentence: the placeholder may stand wherever a value may, also in a header or a footer.
    /// </summary>
    FIELD,
}