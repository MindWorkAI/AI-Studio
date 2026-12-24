using System.Text.Json.Serialization;

namespace AIStudio.Tools.Security;

/// <summary>
/// One passage the runtime identified as a prompt-injection attempt and filtered out.
/// </summary>
/// <remarks>
/// The property names are spelled out because the content stream is deserialized without a
/// naming policy, so the names have to match what the runtime sends verbatim.
/// </remarks>
public sealed record PromptInjectionFinding
{
    /// <summary>
    /// Which rule matched, e.g. "instruction_override". When several did, the one which covers most.
    /// </summary>
    [JsonPropertyName("rule_id")]
    public string RuleId { get; set; } = string.Empty;

    /// <summary>
    /// The rule's family, e.g. "exfiltration".
    /// </summary>
    [JsonPropertyName("category")]
    public PromptInjectionFindingCategory Category { get; set; } = PromptInjectionFindingCategory.UNKNOWN;

    /// <summary>
    /// The sentence up to the removed passage, on a single line.
    /// </summary>
    /// <remarks>
    /// The runtime sends the sentence in three parts rather than with positions: it counts in UTF-8,
    /// while a string of .NET counts in UTF-16. A long sentence is shortened to what stands next to
    /// the passage.
    /// </remarks>
    [JsonPropertyName("before")]
    public string Before { get; set; } = string.Empty;

    /// <summary>
    /// The passage which was removed, as it appeared in the content. Hidden characters in it are named,
    /// such as "⟨U+200B⟩", and a passage in an encoding such as Base64 is shown decoded.
    /// </summary>
    [JsonPropertyName("removed")]
    public string Removed { get; set; } = string.Empty;

    /// <summary>
    /// The rest of the sentence.
    /// </summary>
    [JsonPropertyName("after")]
    public string After { get; set; } = string.Empty;

    /// <summary>
    /// The whole sentence, as it was before the passage was removed.
    /// </summary>
    [JsonIgnore]
    public string Sentence => $"{this.Before}{this.Removed}{this.After}";
}