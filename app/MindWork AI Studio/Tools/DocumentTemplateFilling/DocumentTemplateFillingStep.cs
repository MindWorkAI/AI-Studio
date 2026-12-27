namespace AIStudio.Tools.DocumentTemplateFilling;

/// <summary>
/// How far the preparation of filling a document template got, for its progress.
/// </summary>
public enum DocumentTemplateFillingStep
{
    /// <summary>
    /// AI Studio reads the template and looks for its stored analysis.
    /// </summary>
    READING_TEMPLATE,

    /// <summary>
    /// The AI analyzes the template, which happens once per template file.
    /// </summary>
    ANALYZING_TEMPLATE,

    /// <summary>
    /// The AI decides what of the content goes where in the template.
    /// </summary>
    FILLING_TEMPLATE,
}