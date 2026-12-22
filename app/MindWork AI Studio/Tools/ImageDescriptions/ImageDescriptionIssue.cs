namespace AIStudio.Tools.ImageDescriptions;

/// <summary>
/// Why an image could not be described.
/// </summary>
public enum ImageDescriptionIssue
{
    /// <summary>
    /// Nothing: the image is described.
    /// </summary>
    NONE,

    /// <summary>
    /// No model may describe the image, e.g., because none of the configured ones accepts images.
    /// </summary>
    NO_PROVIDER,

    /// <summary>
    /// The image cannot be read or prepared for the model, see ImageDescriptionOutcome.ImageError.
    /// </summary>
    IMAGE_NOT_PREPARED,

    /// <summary>
    /// The model gave no answer, or none which describes the image.
    /// </summary>
    NO_USABLE_ANSWER,
}