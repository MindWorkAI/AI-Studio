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
    /// The reasoning text as other providers name it, such as Hetzner and OpenRouter.
    /// </summary>
    [JsonPropertyName("reasoning")]
    public JsonElement? RawReasoning { get; set; }

    /// <summary>
    /// The reasoning text of this fragment, whichever of the two fields carried it.
    /// </summary>
    [JsonIgnore]
    public string? ReasoningText => ChatCompletionReasoning.GetText(this.ReasoningContent, this.RawReasoning);

    /// <summary>
    /// Whether the model is reasoning in this fragment, in a field of its own or in a part of the content.
    /// </summary>
    /// <remarks>
    /// Only words count. A server whose model has its thinking switched off may still send the blank
    /// lines of an empty thought, and those must not show the model as thinking.
    /// </remarks>
    [JsonIgnore]
    public bool IsReasoning => !string.IsNullOrWhiteSpace(this.ReasoningText) || ChatCompletionContent.HasThinking(this.RawContent);

    /// <summary>
    /// The fragments of the tool calls the model is asking for.
    /// </summary>
    public IList<ChatCompletionToolCallDelta?>? ToolCalls { get; set; }
}