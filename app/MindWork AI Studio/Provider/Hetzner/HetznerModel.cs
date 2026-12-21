using System.Text.Json.Serialization;

namespace AIStudio.Provider.Hetzner;

/// <summary>
/// One model as Hetzner lists it.
/// </summary>
/// <remarks>
/// Hetzner states the window it serves a model with, which is not always the one the model was
/// built for: Kolibri 1 reads a million tokens by its card, and Hetzner serves a quarter of that.
/// The shared OpenAI-compatible record is read by a dozen providers, and a field only a few of them
/// send has no business in it, which is why this provider brings a data model of its own.
/// </remarks>
/// <param name="Id">The model's ID.</param>
/// <param name="ContextWindowTokens">How much the model reads and writes in one conversation, in tokens.</param>
public readonly record struct HetznerModel(string Id, [property: JsonPropertyName("max_model_len")] int? ContextWindowTokens);