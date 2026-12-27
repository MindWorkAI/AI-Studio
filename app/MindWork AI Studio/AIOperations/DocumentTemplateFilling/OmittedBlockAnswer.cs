namespace AIStudio.AIOperations.DocumentTemplateFilling;

/// <summary>
/// A block of the content which a model leaves out of a Word template, with its reason.
/// </summary>
public sealed record OmittedBlockAnswer
{
    /// <summary>
    /// The ID of the block, e.g., "C1".
    /// </summary>
    public string? Block { get; set; }

    /// <summary>
    /// Why the block goes nowhere, see ContentOmission.
    /// </summary>
    public string? Reason { get; set; }
}