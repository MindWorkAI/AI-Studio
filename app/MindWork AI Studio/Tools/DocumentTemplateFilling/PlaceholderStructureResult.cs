using AIStudio.AIOperations.DocumentStructureAnalysis;
using AIStudio.Tools.TemplatePlaceholders;

namespace AIStudio.Tools.DocumentTemplateFilling;

/// <summary>
/// What the placeholders of AI Studio in a Word template tell about it, see PlaceholderStructure.
/// </summary>
/// <param name="Structure">What the placeholders of the template mean; null for a template without a placeholder AI Studio can fill.</param>
/// <param name="Issues">The placeholders which AI Studio cannot fill, and why.</param>
/// <param name="PlacesTheContent">Whether the placeholders tell where the content goes, so that the template needs no analysis; otherwise, the rest of a template with placeholders still needs it.</param>
public sealed record PlaceholderStructureResult(DocumentStructure? Structure, IReadOnlyList<PlaceholderIssue> Issues, bool PlacesTheContent);