namespace AIStudio.Tools.DocumentWriting;

/// <summary>
/// A document to write.
/// </summary>
/// <param name="Markdown">The text of the document, without the notice that AI generated it.</param>
/// <param name="Disclosure">The notice that AI generated the text, see AIGeneratedContentDisclosureService.DisclosureOf; empty for none.</param>
/// <param name="Format">The format to write. It has to use Pandoc, or the template has to serve it.</param>
/// <param name="TargetPath">The file to write. A file there is replaced as a whole.</param>
/// <param name="Template">The template to write the text into; null to let Pandoc write the document.</param>
internal sealed record DocumentWriteRequest(string Markdown, string Disclosure, FileExportFormat Format, string TargetPath, DocumentWriteTemplate? Template = null);