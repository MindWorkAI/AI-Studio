namespace AIStudio.AIOperations.DocumentStructureAnalysis;

/// <summary>
/// A placeholder of AI Studio which a prepared template holds, e.g., <c>{{meeting.date}}</c>, with every slot which writes it.
/// </summary>
/// <remarks>
/// A value of the placeholder goes into all of its slots, e.g., the date of a meeting in the text and in a header.
/// </remarks>
public sealed record DocumentPlaceholder
{
    /// <summary>
    /// The name as the catalog spells it, e.g., "meeting.date".
    /// </summary>
    public string Name { get; set; } = string.Empty;

    /// <summary>
    /// What the placeholder holds, from the catalog, e.g., "the date of the meeting, session, or event".
    /// </summary>
    public string Meaning { get; set; } = string.Empty;

    /// <summary>
    /// The kind of value the placeholder takes.
    /// </summary>
    public DocumentValueType ValueType { get; set; } = DocumentValueType.TEXT;

    /// <summary>
    /// Whether AI Studio makes the value itself, without a model, e.g., a table of contents.
    /// </summary>
    public bool IsGenerated { get; set; }

    /// <summary>
    /// The IDs of the slots of the outline which write the placeholder, e.g., "S3".
    /// </summary>
    public List<string> SlotIds { get; set; } = [];
}