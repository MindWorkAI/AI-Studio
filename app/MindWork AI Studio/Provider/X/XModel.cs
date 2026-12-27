using System.Text.Json.Serialization;

namespace AIStudio.Provider.X;

/// <summary>
/// One model as xAI lists it.
/// </summary>
/// <remarks>
/// xAI states the window of each model on this route, though not on its route for the language
/// models, which lists their modalities instead. The shared OpenAI-compatible record is read by a
/// dozen providers, and a field only a few of them send has no business in it, which is why this
/// provider brings a data model of its own.
/// </remarks>
/// <param name="Id">The model's ID.</param>
/// <param name="ContextWindowTokens">How much the model reads in one conversation, in tokens, where xAI says.</param>
public readonly record struct XModel(string Id, [property: JsonPropertyName("context_length")] int? ContextWindowTokens);