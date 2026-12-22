using System.Text.Json.Serialization;

namespace AIStudio.AIOperations.ImageDescription;

/// <summary>
/// What a model writes about an image, see DescribedImage.
/// </summary>
public sealed record ImageDescriptionAnswer
{
    public string? Description { get; set; }

    public List<ImageObjectAnswer?>? Objects { get; set; }

    /// <summary>
    /// The text in the image. An image which shows nothing but a number tempts models to leave out the quotes.
    /// </summary>
    [JsonConverter(typeof(ModelAnswerTextConverter))]
    public string? Text { get; set; }

    /// <summary>
    /// The answer to the question, which may be a number or a yes or no.
    /// </summary>
    [JsonConverter(typeof(ModelAnswerTextConverter))]
    public string? Answer { get; set; }
}