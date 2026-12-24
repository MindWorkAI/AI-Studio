using System.Text.Json.Serialization;

namespace AIStudio.Tools.Security;

/// <summary>
/// What the prompt injection filter made of a part of a text.
/// </summary>
/// <remarks>
/// The names on the wire are those of PartKind in runtime/src/prompt_injection/mod.rs.
/// </remarks>
[JsonConverter(typeof(JsonStringEnumConverter<PromptInjectionTextPartKind>))]
public enum PromptInjectionTextPartKind
{
    /// <summary>
    /// The part stays.
    /// </summary>
    [JsonStringEnumMemberName("kept")]
    KEPT,

    /// <summary>
    /// A passage which must not reach a model, and which the user hears about.
    /// </summary>
    [JsonStringEnumMemberName("suspicious")]
    SUSPICIOUS,

    /// <summary>
    /// Invisible characters, such as a zero-width space, which the filter removes without a word: web pages are full of them.
    /// </summary>
    [JsonStringEnumMemberName("invisible")]
    INVISIBLE,
}