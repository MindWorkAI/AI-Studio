using AIStudio.Tools.TemplatePlaceholders;

namespace AIStudio.Tools.Word;

/// <summary>
/// A placeholder of AI Studio in a Word template, with every slot of the outline which writes it.
/// </summary>
/// <param name="Placeholder">The placeholder of the catalog.</param>
/// <param name="SlotIds">The IDs of the slots, e.g., "S3", in the order of the template.</param>
internal sealed record WordPlaceholderGroup(TemplatePlaceholder Placeholder, List<string> SlotIds);