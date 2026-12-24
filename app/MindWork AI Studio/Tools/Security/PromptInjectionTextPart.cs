using System.Text.Json.Serialization;

namespace AIStudio.Tools.Security;

/// <summary>
/// A part of a text which the prompt injection filter took apart, see PromptInjectionGuardService.TakeApartAsync.
/// </summary>
/// <param name="Kind">What the filter made of the part.</param>
/// <param name="Text">The part as it stood in the text.</param>
public readonly record struct PromptInjectionTextPart(
    [property: JsonPropertyName("kind")] PromptInjectionTextPartKind Kind,
    [property: JsonPropertyName("text")] string Text);