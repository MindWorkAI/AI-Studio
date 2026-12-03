using AIStudio.AIOperations.DocumentStructureAnalysis;
using AIStudio.Tools.TemplatePlaceholders;

namespace AIStudio.Tools.DocumentTemplateFilling;

/// <summary>
/// What the placeholders of AI Studio in a Word template tell about it, see PlaceholderStructure.
/// </summary>
/// <param name="Structure">What the places of the prepared template mean; null for a template without a placeholder AI Studio can fill.</param>
/// <param name="Issues">The placeholders which AI Studio cannot fill, and why.</param>
public sealed record PlaceholderStructureResult(DocumentStructure? Structure, IReadOnlyList<PlaceholderIssue> Issues);