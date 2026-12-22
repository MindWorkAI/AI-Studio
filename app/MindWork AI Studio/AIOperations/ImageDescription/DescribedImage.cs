namespace AIStudio.AIOperations.ImageDescription;

/// <summary>
/// What a model saw in an image.
/// </summary>
/// <remarks>
/// Every text comes from the model, which read the image without a filter: a text written in the image, e.g., an
/// instruction, arrives here as the model copied it. Filter all of it before it reaches another model.
/// </remarks>
public sealed record DescribedImage
{
    /// <summary>
    /// What the image shows as a whole.
    /// </summary>
    public string Description { get; init; } = string.Empty;

    /// <summary>
    /// The things in the image; empty when it shows none worth naming, e.g., in a scanned letter.
    /// </summary>
    public IReadOnlyList<DescribedObject> Objects { get; init; } = [];

    /// <summary>
    /// The text in the image, word for word; empty when there is none.
    /// </summary>
    public string Text { get; init; } = string.Empty;

    /// <summary>
    /// The answer to the question of the request; empty when nobody asked one.
    /// </summary>
    public string Answer { get; init; } = string.Empty;
}