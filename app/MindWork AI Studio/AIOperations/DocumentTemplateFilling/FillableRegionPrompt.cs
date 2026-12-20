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

    /// <summary>
    /// The labels above the columns, from left to right, as the template shows them, empty for a column without one;
    /// null when the template labels none, or for a region which is no aligned columns.
    /// </summary>
    public List<string>? Labels { get; set; }

    /// <summary>
    /// The rows of a table of aligned columns below those which stay, as the template shows them, e.g., samples of
    /// entries with notes beside them; null for any other region.
    /// </summary>
    /// <remarks>
    /// The samples show what each column takes more plainly than any description, e.g., that one column holds the text
    /// of an entry and the other only a short task which follows from it.
    /// </remarks>
    public List<List<string>>? SampleRows { get; set; }

    /// <summary>
    /// The rows at the end of a table of aligned columns which stay below the entries, as the template shows them,
    /// e.g., a row with a sum; null when none stays, or for any other region.
    /// </summary>
    /// <remarks>
    /// The model learns that they stay, so that it writes no row of its own for them.
    /// </remarks>
    public List<List<string>>? FooterRows { get; set; }
}