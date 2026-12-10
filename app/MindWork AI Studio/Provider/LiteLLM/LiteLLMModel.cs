using System.Text.Json.Serialization;

namespace AIStudio.Provider.LiteLLM;

/// <summary>
/// One model as a LiteLLM proxy lists it.
/// </summary>
/// <remarks>
/// A proxy of a recent version states the window of each model it serves, taken from its own model
/// catalog or from what its operator wrote into the configuration. Its documentation still shows the
/// bare OpenAI answer of this route, so an older proxy sends no window, and it stays unknown there.
/// The shared OpenAI-compatible record is read by a dozen providers, and a field only a few of them
/// send has no business in it, which is why this provider brings a data model of its own.
/// </remarks>
/// <param name="Id">The model's ID.</param>
/// <param name="ContextWindowTokens">How much the model reads in one conversation, in tokens, where the proxy says.</param>
public readonly record struct LiteLLMModel(string Id, [property: JsonPropertyName("max_input_tokens")] int? ContextWindowTokens);