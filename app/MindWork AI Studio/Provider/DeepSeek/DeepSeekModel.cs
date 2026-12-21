using System.Text.Json.Serialization;

namespace AIStudio.Provider.DeepSeek;

/// <summary>
/// One model as DeepSeek lists it.
/// </summary>
/// <remarks>
/// DeepSeek states the window of each model and a name to show for it. The shared OpenAI-compatible
/// record is read by a dozen providers, and fields only a few of them send have no business in it,
/// which is why this provider brings a data model of its own.
/// </remarks>
/// <param name="Id">The model's ID.</param>
/// <param name="Name">The name DeepSeek shows for the model, where it says.</param>
/// <param name="ContextWindowTokens">How much the model reads and writes in one conversation, in tokens, where DeepSeek says.</param>
public readonly record struct DeepSeekModel(string Id, string? Name, [property: JsonPropertyName("context_window")] int? ContextWindowTokens);