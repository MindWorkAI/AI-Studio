using AIStudio.AIOperations.ImageDescription;

namespace AIStudio.Tools.ImageDescriptions;

/// <summary>
/// The description of one image, as AI Studio keeps it in the data folder.
/// </summary>
/// <remarks>
/// The name of the file decides whether a description fits a request, see ImageDescriptionKey. The model and the
/// question stand in the file only for people who look into the data folder. It names no path of the image, since the
/// same image may lie in several folders, and in other ones on the next computer.
/// </remarks>
public sealed record StoredImageDescription
{
    /// <summary>
    /// The model which described the image.
    /// </summary>
    public string Model { get; set; } = string.Empty;

    /// <summary>
    /// The question about the image; empty when nobody asked one.
    /// </summary>
    public string Question { get; set; } = string.Empty;

    /// <summary>
    /// What the model saw, as it wrote it, without the filter against prompt injections. Filter it with every use.
    /// </summary>
    public DescribedImage Image { get; set; } = new();
}