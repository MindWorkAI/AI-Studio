using AIStudio.AIOperations.ImageDescription;
using AIStudio.Tools.Rust;

namespace AIStudio.Tools.ImageDescriptions;

/// <summary>
/// What a caller learns about an image, or why it learns nothing.
/// </summary>
/// <param name="Issue">Why the image could not be described; NONE when it is.</param>
/// <param name="ImageError">Why the image could not be prepared; NONE for any other issue.</param>
/// <param name="Image">The description, after the filter against prompt injections; null when there is none.</param>
/// <param name="WasStored">Whether the description comes from an earlier request, so that no model saw the image this time.</param>
public sealed record ImageDescriptionOutcome(ImageDescriptionIssue Issue, ModelImageErrorCode ImageError, DescribedImage? Image, bool WasStored)
{
    /// <summary>
    /// An image which could not be described.
    /// </summary>
    /// <param name="issue">Why.</param>
    /// <param name="imageError">Why the image could not be prepared; NONE for any other issue.</param>
    public static ImageDescriptionOutcome Failed(ImageDescriptionIssue issue, ModelImageErrorCode imageError = ModelImageErrorCode.NONE) => new(issue, imageError, null, false);
}