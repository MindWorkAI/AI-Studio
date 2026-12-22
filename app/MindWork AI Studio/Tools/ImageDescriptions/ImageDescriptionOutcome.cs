using AIStudio.AIOperations.ImageDescription;
using AIStudio.Tools.Rust;

namespace AIStudio.Tools.ImageDescriptions;

/// <summary>
/// What a caller learns about an image, or why it learns nothing.
/// </summary>
/// <param name="Issue">Why the caller learns nothing; NONE when it does.</param>
/// <param name="ImageError">Why the image could not be prepared; NONE for any other issue.</param>
/// <param name="Image">The description, after the filter against prompt injections; null when there is none.</param>
/// <param name="Answer">The answer to the question, after the filter as well; empty when nobody asked one.</param>
public sealed record ImageDescriptionOutcome(ImageDescriptionIssue Issue, ModelImageErrorCode ImageError, DescribedImage? Image, string Answer)
{
    /// <summary>
    /// An image about which the caller learns nothing.
    /// </summary>
    /// <param name="issue">Why.</param>
    /// <param name="imageError">Why the image could not be prepared; NONE for any other issue.</param>
    public static ImageDescriptionOutcome Failed(ImageDescriptionIssue issue, ModelImageErrorCode imageError = ModelImageErrorCode.NONE) => new(issue, imageError, null, string.Empty);
}