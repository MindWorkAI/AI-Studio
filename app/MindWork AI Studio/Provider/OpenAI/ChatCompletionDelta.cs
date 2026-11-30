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
    /// The reasoning as it arrived under the name vLLM, DeepSeek, and others use.
    /// </summary>
    /// <remarks>
    /// Read as a raw element, as is the one below: a server which sends something other than a text
    /// here must never make the whole line unreadable, which would drop its content as well.
    /// </remarks>
    [JsonPropertyName("reasoning_content")]
    public JsonElement? RawReasoningContent { get; set; }

    /// <summary>
    /// The reasoning as it arrived under the name Ollama, OpenRouter, Groq, and others use.
    /// </summary>
    [JsonPropertyName("reasoning")]
    public JsonElement? RawReasoning { get; set; }

    /// <summary>
    /// The text of the reasoning, whichever way it arrived, see ContentStreamChunk.Reasoning.
    /// </summary>
    [JsonIgnore]
    public string Reasoning => ChatCompletionReasoning.GetText(this.RawReasoningContent, this.RawReasoning, this.RawContent);
}
