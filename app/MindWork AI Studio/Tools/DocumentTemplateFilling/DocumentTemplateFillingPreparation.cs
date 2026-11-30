using AIStudio.Tools.Word;

namespace AIStudio.Tools.DocumentTemplateFilling;

/// <summary>
/// What an export learned about filling a document template with its content.
/// </summary>
/// <param name="Filling">What goes where, for the writer; null when the export cannot fill the template.</param>
/// <param name="Issue">Why the export cannot fill the template; NONE when it can.</param>
public sealed record DocumentTemplateFillingPreparation(WordTemplateFilling? Filling, DocumentTemplateFillingIssue Issue)
{
    /// <summary>
    /// A preparation after which the export cannot fill the template.
    /// </summary>
    /// <param name="issue">Why.</param>
    /// <returns>The preparation.</returns>
    public static DocumentTemplateFillingPreparation Failed(DocumentTemplateFillingIssue issue) => new(null, issue);
}