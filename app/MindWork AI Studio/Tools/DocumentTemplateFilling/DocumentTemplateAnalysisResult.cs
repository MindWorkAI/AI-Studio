using AIStudio.Tools.Word;

namespace AIStudio.Tools.DocumentTemplateFilling;

/// <summary>
/// What an export learns about a Word template before it fills it.
/// </summary>
/// <param name="Outline">The outline of the template, with its texts filtered for prompt injections, unless its placeholders of AI Studio tell where the content goes, so that none of its texts reaches a model; null when the template cannot be read.</param>
/// <param name="Analysis">What the places and parts of the template mean; null when the template could not be analyzed.</param>
/// <param name="Issue">Why the template could not be analyzed; NONE when it is.</param>
/// <param name="HoldsPlaceholderOfTheContent">Whether a placeholder of AI Studio takes the content, e.g., <c>{{content}}</c>, so that the content goes there also when no plan of the AI task fills the template; such a template needs no analysis.</param>
/// <param name="IsPrepared">Whether the placeholders of AI Studio tell where the content goes, so that the structure comes from them rather than from an analysis, and no text of the template reaches a model; false for a template which an analysis has to read, also one whose placeholders take only values.</param>
/// <param name="FileHash">The SHA-256 of the template file whose outline this is, as lowercase hexadecimal digits, so that a plan made for the outline fills only that file, see WordTemplateFilling.FileHash; null when the template cannot be read.</param>
public sealed record DocumentTemplateAnalysisResult(WordTemplateOutline? Outline, DocumentTemplateAnalysis? Analysis, DocumentTemplateAnalysisIssue Issue, bool HoldsPlaceholderOfTheContent = false, bool IsPrepared = false, string? FileHash = null)
{
    /// <summary>
    /// Whether the template is analyzed, so that an export can fill it.
    /// </summary>
    public bool IsAnalyzed => this.Issue is DocumentTemplateAnalysisIssue.NONE && this.Outline is not null && this.Analysis is not null;

    /// <summary>
    /// A template which could not be analyzed.
    /// </summary>
    /// <param name="issue">Why.</param>
    /// <param name="outline">The outline, when the template could be read.</param>
    /// <returns>The result.</returns>
    public static DocumentTemplateAnalysisResult Failed(DocumentTemplateAnalysisIssue issue, WordTemplateOutline? outline = null) => new(outline, null, issue);
}