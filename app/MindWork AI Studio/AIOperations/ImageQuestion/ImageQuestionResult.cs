using AIStudio.Tools.Rust;

namespace AIStudio.AIOperations.ImageQuestion;

/// <summary>
/// The result of asking a model about an image.
/// </summary>
/// <param name="IsAnswered">Whether the model gave a usable answer.</param>
/// <param name="Reason">Why there is no usable answer; empty when there is one.</param>
/// <param name="ImageError">Why AI Studio could not prepare the image for the model; NONE when it could.</param>
/// <param name="Answer">What the model answered, without the filter against prompt injections; empty unless IsAnswered is true.</param>
public sealed record ImageQuestionResult(bool IsAnswered, string Reason, ModelImageErrorCode ImageError, string Answer)
{
    /// <summary>
    /// A result with an answer.
    /// </summary>
    /// <param name="answer">What the model answered.</param>
    /// <returns>The result, with IsAnswered being true.</returns>
    public static ImageQuestionResult Answered(string answer) => new(true, string.Empty, ModelImageErrorCode.NONE, answer);

    /// <summary>
    /// A result without a usable answer, e.g., because the model gave none or its JSON was not what the prompt asks for.
    /// </summary>
    /// <param name="reason">Why there is no usable answer.</param>
    /// <returns>The result, with IsAnswered being false.</returns>
    public static ImageQuestionResult NotAnswered(string reason) => new(false, reason, ModelImageErrorCode.NONE, string.Empty);

    /// <summary>
    /// A result without an answer, because the image never reached the model.
    /// </summary>
    /// <param name="imageError">Why AI Studio could not prepare the image.</param>
    /// <returns>The result, with IsAnswered being false.</returns>
    public static ImageQuestionResult NotPrepared(ModelImageErrorCode imageError) => new(false, $"The image could not be prepared for the model: {imageError}.", imageError, string.Empty);
}