namespace AIStudio.AIOperations.DocumentStructureAnalysis;

/// <summary>
/// What a slot of the outline of a Word template means.
/// </summary>
public sealed record DocumentSlotMeaning
{
    /// <summary>
    /// The ID of the slot in the outline, e.g., "S3".
    /// </summary>
    public string Id { get; set; } = string.Empty;

    /// <summary>
    /// What the slot is for.
    /// </summary>
    public DocumentSlotRole Role { get; set; } = DocumentSlotRole.FIXED;

    /// <summary>
    /// What the slot holds, in a few words, e.g., "date of the letter"; empty when the model said nothing.
    /// </summary>
    public string Meaning { get; set; } = string.Empty;

    /// <summary>
    /// What kind of value the slot takes.
    /// </summary>
    public DocumentValueType ValueType { get; set; } = DocumentValueType.TEXT;
}