using AIStudio.AIOperations.ImageDescription;
using AIStudio.Chat;
using AIStudio.Tools.Rust;

namespace AIStudio.Tools.ImageDescriptions;

/// <summary>
/// What a caller learns about an image, or why it learns nothing.
/// </summary>
/// <param name="Issue">What is missing; NONE when nothing is. Only NO_USABLE_ANSWER comes with a description.</param>
/// <param name="ImageError">Why the image could not be prepared; NONE for any other issue.</param>
/// <param name="Image">The description, after the filter against prompt injections; null when there is none.</param>
/// <param name="Answer">The answer to the question, after the filter as well; empty when nobody asked one, or when there is no usable one.</param>
public sealed record ImageDescriptionOutcome(ImageDescriptionIssue Issue, ModelImageErrorCode ImageError, DescribedImage? Image, string Answer)
{
    /// <summary>
    /// What a model gets instead of the image; null when there is no description.
    /// </summary>
    public AttachedImageText? TextForModel => this.Image is null ? null : new(DescribedImageText.WriteForModel(this.Image), this.Answer);

    /// <summary>
    /// An image about which the caller learns nothing.
    /// </summary>
    /// <param name="issue">Why.</param>
    /// <param name="imageError">Why the image could not be prepared; NONE for any other issue.</param>
    public static ImageDescriptionOutcome Failed(ImageDescriptionIssue issue, ModelImageErrorCode imageError = ModelImageErrorCode.NONE) => new(issue, imageError, null, string.Empty);
}