using System.Text.Json.Serialization;

namespace AIStudio.Provider.Helmholtz;

/// <summary>
/// One model as Blablador lists it.
/// </summary>
/// <remarks>
/// Blablador serves its models with vLLM, which states the window each model was started with as
/// max_model_len. The shared OpenAI-compatible record is read by a dozen providers, and a field only
/// a few of them send has no business in it, which is why this provider brings a data model of its own.
/// </remarks>
/// <param name="Id">The model's ID.</param>
/// <param name="ContextWindowTokens">How much the model reads and writes in one conversation, in tokens, where Blablador says.</param>
public readonly record struct HelmholtzModel(string Id, [property: JsonPropertyName("max_model_len")] int? ContextWindowTokens);