using System.Text.Json.Serialization;

namespace AIStudio.Tools.Rust;

/// <param name="Text">The content to filter.</param>
/// <param name="Kind">What the content consists of, which decides how the runtime reads it.</param>
public readonly record struct SanitizePromptInjectionsRequest(
    [property: JsonPropertyName("text")] string Text,
    [property: JsonPropertyName("kind")] PromptInjectionTextKind Kind);