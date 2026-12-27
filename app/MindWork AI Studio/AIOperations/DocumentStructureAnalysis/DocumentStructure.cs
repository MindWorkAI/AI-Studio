namespace AIStudio.AIOperations.DocumentStructureAnalysis;

/// <summary>
/// What the places and parts of a Word template mean, as a model found out and AI Studio checked against the outline of
/// the template, or as the placeholders of AI Studio in the template tell, or both.
/// </summary>
/// <remarks>
/// Every slot of the outline has its meaning here, in the order of the outline: a slot which the model left out
/// counts as fixed text, which an export leaves as it is. The regions do not overlap and run in the order of the body.
/// </remarks>
public sealed record DocumentStructure
{
    /// <summary>
    /// What kind of document the template is for, e.g., "letter", "report", or "minutes".
    /// </summary>
    public string DocumentKind { get; set; } = string.Empty;

    /// <summary>
    /// The language of the template, e.g., "de-DE"; null when the model could not tell.
    /// </summary>
    public string? Language { get; set; }

    /// <summary>
    /// The meaning of each slot of the outline.
    /// </summary>
    public List<DocumentSlotMeaning> Slots { get; set; } = [];

    /// <summary>
    /// The parts of the body which take the content to export.
    /// </summary>
    public List<DocumentRegion> Regions { get; set; } = [];

    /// <summary>
    /// The placeholders of AI Studio which the template holds, outside the rows which repeat; empty for a template without them.
    /// </summary>
    /// <remarks>
    /// Their slots count as fixed text above, since the placeholders take their values by their names. When they tell
    /// where the content goes, no model analyzed the template, and it has no regions; when they take only values, the
    /// analysis found out what the rest of the template means, see PlaceholderStructure.
    /// </remarks>
    public List<DocumentPlaceholder> Placeholders { get; set; } = [];

    /// <summary>
    /// The rows of tables which repeat for each entry, through placeholders of AI Studio; empty for a template without them.
    /// </summary>
    public List<DocumentCollection> Collections { get; set; } = [];
}