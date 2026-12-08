using AIStudio.Settings;

namespace AIStudio.Tools;

/// <summary>
/// What the user chose in an export menu for documents, see DocumentFormatMenuItems.
/// </summary>
/// <param name="Format">The format to write, e.g., Word.</param>
/// <param name="DocumentTemplate">The template to export into; null to write the document without one.</param>
public sealed record DocumentExportChoice(FileExportFormat Format, DocumentTemplate? DocumentTemplate);