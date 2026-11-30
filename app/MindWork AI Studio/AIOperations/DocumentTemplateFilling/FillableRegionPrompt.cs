using AIStudio.AIOperations.DocumentStructureAnalysis;

namespace AIStudio.AIOperations.DocumentTemplateFilling;

/// <summary>
/// A region of a Word template which a model fills with content, as it reads it in the prompt.
/// </summary>
public sealed record FillableRegionPrompt
{
    /// <summary>
    /// The ID of the region, e.g., "R1".
    /// </summary>
    public string Id { get; set; } = string.Empty;

    /// <summary>
    /// How the region takes the content.
    /// </summary>
    public DocumentRegionKind Kind { get; set; } = DocumentRegionKind.FLOW;

    /// <summary>
    /// What the region holds, e.g., "text of the letter".
    /// </summary>
    public string Meaning { get; set; } = string.Empty;

    /// <summary>
    /// What each column holds, from left to right, for aligned columns; null for any other region.
    /// </summary>
    public List<string>? Columns { get; set; }
}