using AIStudio.Tools.TemplatePlaceholders;

namespace AIStudio.Tools;

/// <summary>
/// The placeholders of AI Studio which a document template holds, see DocumentTemplatePlaceholderCheck.
/// </summary>
/// <param name="Placeholders">The placeholders which AI Studio fills, each once, in the order of the template.</param>
/// <param name="Issues">The placeholders which AI Studio cannot fill, and why.</param>
public sealed record DocumentTemplatePlaceholders(IReadOnlyList<TemplatePlaceholder> Placeholders, IReadOnlyList<PlaceholderIssue> Issues);