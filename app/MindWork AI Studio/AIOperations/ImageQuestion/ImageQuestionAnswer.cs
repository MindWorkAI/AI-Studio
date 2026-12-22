using System.Text.Json.Serialization;

namespace AIStudio.AIOperations.ImageQuestion;

/// <summary>
/// What a model writes when it answers a question about an image.
/// </summary>
public sealed record ImageQuestionAnswer
{
    /// <summary>
    /// The answer, which may be a number or a yes or no. Such an answer tempts models to leave out the quotes.
    /// </summary>
    [JsonConverter(typeof(ModelAnswerTextConverter))]
    public string? Answer { get; set; }
}