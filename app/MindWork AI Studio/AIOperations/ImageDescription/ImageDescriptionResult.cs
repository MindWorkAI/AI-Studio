using AIStudio.Tools.Rust;

namespace AIStudio.AIOperations.ImageDescription;

/// <summary>
/// The result of describing an image.
/// </summary>
/// <param name="IsAnswered">Whether the model gave a usable answer.</param>
/// <param name="Reason">Why there is no usable answer; empty when there is one.</param>
/// <param name="ImageError">Why AI Studio could not prepare the image for the model; NONE when it could.</param>
/// <param name="Image">What the model saw; null unless IsAnswered is true.</param>
public sealed record ImageDescriptionResult(bool IsAnswered, string Reason, ModelImageErrorCode ImageError, DescribedImage? Image)
{
    /// <summary>
    /// A result with a description.
    /// </summary>
    /// <param name="image">What the model saw.</param>
    /// <returns>The result, with IsAnswered being true.</returns>
    public static ImageDescriptionResult Answered(DescribedImage image) => new(true, string.Empty, ModelImageErrorCode.NONE, image);

    /// <summary>
    /// A result without a usable answer, e.g., because the model gave none or its JSON was not what the prompt asks for.
    /// </summary>
    /// <param name="reason">Why there is no usable answer.</param>
    /// <returns>The result, with IsAnswered being false.</returns>
    public static ImageDescriptionResult NotAnswered(string reason) => new(false, reason, ModelImageErrorCode.NONE, null);

    /// <summary>
    /// A result without an answer, because the image never reached the model.
    /// </summary>
    /// <param name="imageError">Why AI Studio could not prepare the image.</param>
    /// <returns>The result, with IsAnswered being false.</returns>
    public static ImageDescriptionResult NotPrepared(ModelImageErrorCode imageError) => new(false, $"The image could not be prepared for the model: {imageError}.", imageError, null);
}