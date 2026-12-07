using AIStudio.Tools.Word;

namespace AIStudio.Tools.DocumentTemplateFilling;

/// <summary>
/// What an export learned about filling a document template with its content.
/// </summary>
/// <remarks>
/// Whether a placeholder takes the content tells the user where the content went when the export could not fill the
/// template as the AI task planned: into that placeholder, see WordPlaceholderFallback, or else in place of the sample text.
/// </remarks>
/// <param name="Filling">What goes where, for the writer; null when the export cannot fill the template.</param>
/// <param name="Issue">Why the export cannot fill the template; NONE when it can.</param>
/// <param name="HoldsPlaceholderOfTheContent">Whether a placeholder of AI Studio takes the content, e.g., <c>{{content}}</c>; false also when the template could not be read.</param>
public sealed record DocumentTemplateFillingPreparation(WordTemplateFilling? Filling, DocumentTemplateFillingIssue Issue, bool HoldsPlaceholderOfTheContent)
{
    /// <summary>
    /// A preparation after which the export cannot fill the template.
    /// </summary>
    /// <param name="issue">Why.</param>
    /// <param name="holdsPlaceholderOfTheContent">Whether a placeholder of AI Studio takes the content.</param>
    /// <returns>The preparation.</returns>
    public static DocumentTemplateFillingPreparation Failed(DocumentTemplateFillingIssue issue, bool holdsPlaceholderOfTheContent) => new(null, issue, holdsPlaceholderOfTheContent);
}