using System.Text.Json.Serialization;

namespace AIStudio.Tools.Rust;

/// <summary>
/// What a text for the prompt injection filter of the runtime consists of, which decides how the runtime reads it.
/// </summary>
/// <remarks>
/// The names on the wire are those of TextKind in runtime/src/prompt_injection/mod.rs.
/// </remarks>
[JsonConverter(typeof(JsonStringEnumConverter<PromptInjectionTextKind>))]
public enum PromptInjectionTextKind
{
    /// <summary>
    /// Prose, code, or data, as documents, web pages, and mails hold them.
    /// </summary>
    [JsonStringEnumMemberName("content")]
    CONTENT,

    /// <summary>
    /// Names, such as the paths of files and folders, whose words are often joined without a space.
    /// </summary>
    [JsonStringEnumMemberName("names")]
    NAMES
}