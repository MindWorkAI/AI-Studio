using System.Text.Json.Serialization;

namespace AIStudio.AIOperations.ImageDescription;

/// <summary>
/// What a model writes about one kind of thing in an image, see DescribedObject.
/// </summary>
public sealed record ImageObjectAnswer
{
    public string? Name { get; set; }

    /// <summary>
    /// How many there are. A text, because "about 40" is an honest answer and 40 would not be; models write a plain
    /// number without quotes nevertheless.
    /// </summary>
    [JsonConverter(typeof(ModelAnswerTextConverter))]
    public string? Count { get; set; }

    public string? Details { get; set; }
}