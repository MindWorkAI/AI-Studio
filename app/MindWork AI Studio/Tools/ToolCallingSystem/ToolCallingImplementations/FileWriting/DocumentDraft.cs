using AIStudio.Tools.DocumentWriting;

namespace AIStudio.Tools.ToolCallingSystem.ToolCallingImplementations.FileWriting;

/// <summary>
/// A document which a tool is about to write, with what the model should know about it.
/// </summary>
/// <param name="Markdown">The text of the document.</param>
/// <param name="Disclosure">The notice that AI generated the text, see AIGeneratedContentDisclosureService.DisclosureOf; empty for none.</param>
/// <param name="Template">The template to write into; null without one.</param>
/// <param name="Issues">What the document lacks, or holds although the model did not ask for it, e.g., placeholders without a value.</param>
/// <param name="IsFilledByTheCall">Whether the values of the call decide what goes where in the template, so that a document which does not follow them would lack them.</param>
internal sealed record DocumentDraft(string Markdown, string Disclosure, DocumentWriteTemplate? Template, IReadOnlyList<string> Issues, bool IsFilledByTheCall = false);