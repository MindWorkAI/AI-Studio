namespace AIStudio.Tools.DocumentTemplateFilling;

/// <summary>
/// Why an export cannot fill a document template, so that it writes the content as without the AI task instead: into the
/// placeholder of the content of a prepared template, or else in place of the sample text.
/// </summary>
public enum DocumentTemplateFillingIssue
{
    /// <summary>
    /// Nothing: the export fills the template.
    /// </summary>
    NONE,

    /// <summary>
    /// AI Studio cannot read the template for its analysis.
    /// </summary>
    TEMPLATE_UNREADABLE,

    /// <summary>
    /// The template is too long for its analysis.
    /// </summary>
    TEMPLATE_TOO_LONG,

    /// <summary>
    /// No provider may analyze the template, e.g., because none reaches the minimum confidence of the AI task.
    /// </summary>
    NO_PROVIDER_FOR_ANALYSIS,

    /// <summary>
    /// The model gave no analysis which fits the template.
    /// </summary>
    NO_USABLE_ANALYSIS,

    /// <summary>
    /// No provider may see the content, e.g., because the content demands more confidence than every provider reaches.
    /// </summary>
    NO_PROVIDER,

    /// <summary>
    /// The model gave no answer about what goes where which fits the template and the content.
    /// </summary>
    NO_USABLE_ANSWER,
}