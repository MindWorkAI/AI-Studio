using System.Globalization;

using AIStudio.Tools.Word;

namespace AIStudio.Tools.ToolCallingSystem.ToolCallingImplementations.FileWriting;

/// <summary>
/// What goes where in a prepared template, as PreparedTemplatePlanner worked it out from the arguments of a call.
/// </summary>
/// <param name="Markdown">Every Markdown text of the call as one.</param>
/// <param name="Content">The same text, split into the blocks which the plan places.</param>
/// <param name="Plan">What goes where, checked against the template.</param>
/// <param name="Culture">The culture of the language of the template, for its dates.</param>
/// <param name="Issues">What the document lacks, or holds although the model did not ask for it.</param>
internal sealed record PlannedTemplate(string Markdown, WordContent Content, WordFillPlan Plan, CultureInfo Culture, IReadOnlyList<string> Issues);