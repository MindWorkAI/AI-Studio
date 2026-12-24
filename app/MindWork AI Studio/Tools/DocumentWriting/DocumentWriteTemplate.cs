using AIStudio.Tools.DocumentTemplateFilling;
using AIStudio.Tools.Word;

namespace AIStudio.Tools.DocumentWriting;

/// <summary>
/// The template which a document is written into, and how the text gets there.
/// </summary>
/// <remarks>
/// Who works out what goes where differs: an AI task for an export, or the model of the chat for a prepared template,
/// which passes the values itself. The writer therefore only asks for the plan, and learns whether there is one.
/// Without a plan, the text goes into the placeholder of the content of a prepared template, and takes the place of
/// the sample text of any other, see WordPlaceholderFallback.
/// </remarks>
/// <param name="FilePath">The path of the template, a .docx or a .dotx.</param>
/// <param name="Content">The text split into its blocks, see DocumentWriter.ContentOf.</param>
/// <param name="HeadingLevels">The heading levels of the text which become the first heading level of the template.</param>
/// <param name="Placeholders">What filling the placeholders without a plan needs.</param>
/// <param name="PrepareFillingAsync">Works out what goes where in the template; null to write the text without a plan.</param>
internal sealed record DocumentWriteTemplate(
    string FilePath,
    WordContent Content,
    WordHeadingLevels HeadingLevels,
    WordPlaceholderFallbackOptions Placeholders,
    Func<CancellationToken, Task<DocumentTemplateFillingPreparation>>? PrepareFillingAsync = null);