using System.Text.Json.Serialization;

namespace AIStudio.Tools.Rust;

/// <param name="Texts">The contents to filter. The runtime answers with one result per entry, in this order.</param>
/// <param name="Kind">What all the contents consist of, which decides how the runtime reads them.</param>
/// <param name="WithParts">Whether each result also takes its content apart, see SanitizePromptInjectionsResponse.Parts.</param>
public readonly record struct SanitizePromptInjectionsBatchRequest(
    [property: JsonPropertyName("texts")] IReadOnlyList<string> Texts,
    [property: JsonPropertyName("kind")] PromptInjectionTextKind Kind,
    [property: JsonPropertyName("with_parts")] bool WithParts);