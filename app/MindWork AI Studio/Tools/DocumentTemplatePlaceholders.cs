using AIStudio.Tools.TemplatePlaceholders;

namespace AIStudio.Tools;

/// <summary>
/// The placeholders of AI Studio which a document template holds, see DocumentTemplatePlaceholderCheck.
/// </summary>
/// <param name="Placeholders">The placeholders which AI Studio fills, each once, in the order of the template.</param>
/// <param name="Issues">The placeholders which AI Studio cannot fill, and why.</param>
/// <param name="PlacesTheContent">Whether the placeholders of a Word template tell where the content goes, so that AI
/// Studio needs no analysis of it; otherwise, the AI analyzes the rest of the template. Null for a kind of template
/// which AI Studio never analyzes, e.g., a PowerPoint template.</param>
public sealed record DocumentTemplatePlaceholders(IReadOnlyList<TemplatePlaceholder> Placeholders, IReadOnlyList<PlaceholderIssue> Issues, bool? PlacesTheContent);