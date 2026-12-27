namespace AIStudio.Tools.ImageDescriptions;

/// <summary>
/// Why an image could not be described, or a question about it not be answered.
/// </summary>
public enum ImageDescriptionIssue
{
    /// <summary>
    /// Nothing: the image is described, and the question is answered when there was one.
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
    /// The model said nothing, or nothing which describes the image.
    /// </summary>
    NO_USABLE_DESCRIPTION,

    /// <summary>
    /// The model said nothing which answers the question about the image. The description is there all the same.
    /// </summary>
    NO_USABLE_ANSWER,
}