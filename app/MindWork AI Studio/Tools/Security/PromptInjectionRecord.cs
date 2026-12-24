using System.Text.Json.Serialization;

namespace AIStudio.Tools.Security;

/// <summary>
/// What was filtered out of one source, as the user reads it and as an answer stores it.
/// </summary>
/// <remarks>
/// Stored in the chat file, so it holds plain values. Never changed once it is in a list which the
/// user interface may read, see PromptInjectionRecordExtensions.Including.
/// </remarks>
public sealed record PromptInjectionRecord
{
    /// <summary>
    /// The most findings kept for one source, however many passages were removed from it.
    /// </summary>
    /// <remarks>
    /// The same number as MAX_FINDINGS of the runtime, which caps the findings of one text. A source
    /// may consist of many texts, such as the mails of a mailbox.
    /// </remarks>
    public const int MAX_FINDINGS = 12;

    /// <summary>
    /// What kind of source it was.
    /// </summary>
    public PromptInjectionSourceKind SourceKind { get; set; }

    /// <summary>
    /// The short name of the source, such as the name of a file without its folder.
    /// </summary>
    public string SourceName { get; set; } = string.Empty;

    /// <summary>
    /// The whole name of the source, such as the path of a file.
    /// </summary>
    public string SourceLabel { get; set; } = string.Empty;

    /// <summary>
    /// The removed passages, each different one once, and no more than MAX_FINDINGS.
    /// </summary>
    public List<PromptInjectionFinding> Findings { get; set; } = [];

    /// <summary>
    /// How many passages were removed in total, which may exceed the number of findings.
    /// </summary>
    public int RedactedCount { get; set; }

    /// <summary>
    /// The source, as the filter knows it.
    /// </summary>
    [JsonIgnore]
    public PromptInjectionSource Source => new(this.SourceKind, this.SourceLabel) { NotificationLabel = this.SourceName };
}