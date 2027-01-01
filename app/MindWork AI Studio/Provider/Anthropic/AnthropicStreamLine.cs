using System.Text.Json;

namespace AIStudio.Provider.Anthropic;

/// <summary>
/// One line of a streamed Anthropic messages call.
/// </summary>
/// <param name="Type">The kind of event this line reports.</param>
/// <param name="Index">Which content block the event belongs to; blocks are correlated by it.</param>
/// <param name="ContentBlock">The block as it opens, for a content block start.</param>
/// <param name="Delta">The piece this event adds, for a content block delta or a message delta.</param>
public readonly record struct AnthropicStreamLine(string? Type, int Index, JsonElement ContentBlock, AnthropicStreamDelta Delta)
{
    /// <summary>
    /// The message the stream opens with, for a message start.
    /// </summary>
    /// <remarks>
    /// Not a positional parameter, because nobody but the serializer ever builds this line with
    /// one. It is what states the usage, for the reason given at ResponseStreamLine.GetUsage.
    /// </remarks>
    public AnthropicStreamMessage? Message { get; init; }

    /// <summary>
    /// What the message cost up to here, for a message delta.
    /// </summary>
    public JsonElement? Usage { get; init; }

    /// <summary>
    /// States what the model wrote, for a message delta.
    /// </summary>
    /// <remarks>
    /// The message start has such a number as well, but it counts only the first tokens. This one is cumulative and
    /// includes the thinking.
    /// </remarks>
    /// <returns>The output, or OutputTokenUsage.UNKNOWN when the line states nothing about it.</returns>
    public OutputTokenUsage GetOutputUsage() => new(this.Usage.Find("output_tokens").ReadTokens(), this.Usage.Find("output_tokens_details").Find("thinking_tokens").ReadTokens());
}