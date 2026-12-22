namespace AIStudio.AIOperations.ImageDescription;

/// <summary>
/// One kind of thing a model saw in an image.
/// </summary>
public sealed record DescribedObject
{
    /// <summary>
    /// What it is, e.g., "bicycle".
    /// </summary>
    public string Name { get; init; } = string.Empty;

    /// <summary>
    /// How many of them there are, as the model put it, e.g., "3" or "about 40"; empty when it did not say.
    /// </summary>
    public string Count { get; init; } = string.Empty;

    /// <summary>
    /// What they look like and where they are; empty when the model did not say.
    /// </summary>
    public string Details { get; init; } = string.Empty;
}