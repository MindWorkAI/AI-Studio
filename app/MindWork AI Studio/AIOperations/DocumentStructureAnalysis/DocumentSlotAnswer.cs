namespace AIStudio.AIOperations.DocumentStructureAnalysis;

/// <summary>
/// What a model writes about one slot of the outline of a Word template, see DocumentSlotMeaning.
/// </summary>
public sealed record DocumentSlotAnswer
{
    public string? Id { get; set; }

    public string? Role { get; set; }

    public string? Meaning { get; set; }

    public string? ValueType { get; set; }
}