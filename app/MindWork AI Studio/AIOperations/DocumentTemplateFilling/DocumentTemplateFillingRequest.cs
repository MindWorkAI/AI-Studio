using System.Globalization;

using AIStudio.AIOperations.DocumentStructureAnalysis;
using AIStudio.Chat;
using AIStudio.Tools.Word;

namespace AIStudio.AIOperations.DocumentTemplateFilling;

/// <summary>
/// The content of an export and a Word template, for a model to decide what goes where.
/// </summary>
/// <param name="Outline">The outline of the template, with its texts already filtered for prompt injections.</param>
/// <param name="Structure">What the places and parts of the template mean.</param>
/// <param name="ContentBlocks">The blocks of the content at the top level, as Markdown, in their order, already filtered for prompt injections.</param>
/// <param name="Today">The date of the export.</param>
/// <param name="Culture">The culture of the language of the user, for the dates of a template which states no language of its own.</param>
/// <param name="Restrictions">What the content demands of every provider which sees it, e.g., from the chat which wrote it.</param>
/// <param name="MayRewrite">Whether the model may write blocks anew so that the content fits the template; otherwise it takes every block over as it is.</param>
public sealed record DocumentTemplateFillingRequest(WordTemplateOutline Outline, DocumentStructure Structure, IReadOnlyList<string> ContentBlocks, DateOnly Today, CultureInfo Culture, ChatRestrictions Restrictions, bool MayRewrite);