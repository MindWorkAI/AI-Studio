using System.Text.Json.Serialization;

namespace AIStudio.Provider.Anthropic;

/// <summary>
/// One model as Anthropic lists it.
/// </summary>
/// <remarks>
/// Anthropic states the window of each model next to its display name. The shared OpenAI-compatible
/// record is read by a dozen providers, and a field only a few of them send has no business in it,
/// which is why this provider brings a data model of its own. An answer without the window leaves it
/// unknown, as it was before Anthropic began to send it.
/// </remarks>
/// <param name="Id">The model's ID.</param>
/// <param name="DisplayName">The name Anthropic shows for the model.</param>
/// <param name="ContextWindowTokens">How much the model reads in one conversation, in tokens, where Anthropic says.</param>
public readonly record struct AnthropicModel(string Id, string? DisplayName, [property: JsonPropertyName("max_input_tokens")] int? ContextWindowTokens);