using System.Text.Json;
using System.Text.Json.Serialization;

namespace AIStudio.Provider.OpenAI;

/// <summary>
/// The delta text of a choice.
/// </summary>
public sealed record ChatCompletionDelta
{
    [JsonPropertyName("content")]
    public JsonElement? RawContent { get; set; }

    [JsonIgnore]
    public string Content => ChatCompletionContent.GetText(this.RawContent) ?? string.Empty;

    /// <summary>
    /// The reasoning text some providers stream next to the answer.
    /// </summary>
    /// <remarks>
    /// Read only to tell that the model is reasoning, see ContentStreamChunk.IsReasoning.
    /// </remarks>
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
    [JsonIgnore]
    public bool IsReasoning => !string.IsNullOrEmpty(this.ReasoningText) || ChatCompletionContent.HasThinking(this.RawContent);
}
