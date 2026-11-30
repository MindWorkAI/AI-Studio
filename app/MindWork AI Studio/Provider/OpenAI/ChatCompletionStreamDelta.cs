using System.Text.Json;
using System.Text.Json.Serialization;

namespace AIStudio.Provider.OpenAI;

/// <summary>
/// What one choice of a streamed Chat Completions answer adds in this line.
/// </summary>
/// <remarks>
/// This is the delta of the plain text path plus the two fields that path has no use for: the
/// reasoning as it goes back with the next round, and the tool calls the model asks for.
/// </remarks>
public sealed record ChatCompletionStreamDelta
{
    /// <summary>
    /// The content as it arrived: a string for most providers, a list of parts for some.
    /// </summary>
    [JsonPropertyName("content")]
    public JsonElement? RawContent { get; set; }

    /// <summary>
    /// The text of this fragment, whichever shape it arrived in.
    /// </summary>
    [JsonIgnore]
    public string Content => ChatCompletionContent.GetText(this.RawContent) ?? string.Empty;

    /// <summary>
    /// The reasoning text some providers stream next to the answer.
    /// </summary>
    public string? ReasoningContent { get; set; }

    /// <summary>
    /// The reasoning under the other name some servers use, read only to show it, see ChatCompletionReasoning.
    /// </summary>
    [JsonPropertyName("reasoning")]
    public JsonElement? RawReasoning { get; set; }

    /// <summary>
    /// The reasoning to show, whichever way it arrived, see ContentStreamChunk.Reasoning.
    /// What goes back with the next round is ReasoningContent alone, as it always was.
    /// </summary>
    [JsonIgnore]
    public string Reasoning => string.IsNullOrEmpty(this.ReasoningContent)
        ? ChatCompletionReasoning.GetText(null, this.RawReasoning, this.RawContent)
        : this.ReasoningContent;

    /// <summary>
    /// The fragments of the tool calls the model is asking for.
    /// </summary>
    public IList<ChatCompletionToolCallDelta?>? ToolCalls { get; set; }
}