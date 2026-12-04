namespace AIStudio.Tools.DocumentTemplateFilling;

/// <summary>
/// Why a Word template could not be analyzed.
/// </summary>
public enum DocumentTemplateAnalysisIssue
{
    /// <summary>
    /// Nothing: the template is analyzed.
    /// </summary>
    NONE,

    /// <summary>
    /// AI Studio cannot read the template, e.g., because its file is missing, damaged, or too large.
    /// </summary>
    TEMPLATE_UNREADABLE,

    /// <summary>
    /// The body of the template has more blocks than the outline lists, so that an analysis would leave the sample text
    /// of the rest in every document, see WordTemplateOutline.OmittedBlocks.
    /// </summary>
    TEMPLATE_TOO_LONG,

    /// <summary>
    /// No provider may analyze the template, e.g., because none reaches the minimum confidence of the AI task.
    /// </summary>
    NO_PROVIDER,

    /// <summary>
    /// The model gave no answer which fits the template.
    /// </summary>
    NO_USABLE_ANSWER,
}