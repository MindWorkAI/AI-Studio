using System.Text.Json.Serialization;

using AIStudio.Tools.Security;

namespace AIStudio.Tools.FileReading;

// ReSharper disable UnusedAutoPropertyAccessor.Global
// ReSharper disable ClassNeverInstantiated.Global

/// <summary>
/// The outline of a file, as the runtime sends it: what the file holds, and what stands where.
/// </summary>
/// <remarks>
/// The titles of the entries and the first line of a CSV file passed the prompt injection filter of the runtime, whose
/// findings come along.
/// </remarks>
public sealed class FileOutlineResponse
{
    /// <summary>
    /// The format the runtime reads the file as, such as "pdf" or "csv".
    /// </summary>
    [JsonPropertyName("format")]
    public string Format { get; set; } = string.Empty;

    /// <summary>
    /// What the units of the file count, in the wire format of the runtime, see ParsedUnit.
    /// </summary>
    [JsonPropertyName("unit")]
    public string? Unit { get; set; }

    /// <summary>
    /// How many units the file holds, where the runtime knows it exactly.
    /// </summary>
    [JsonPropertyName("unit_count")]
    public int? UnitCount { get; set; }

    /// <summary>
    /// The first line of a CSV file, which usually names its columns.
    /// </summary>
    [JsonPropertyName("first_line")]
    public string? FirstLine { get; set; }

    [JsonPropertyName("entries")]
    public List<FileOutlineEntry> Entries { get; set; } = [];

    /// <summary>
    /// Whether more entries follow those sent.
    /// </summary>
    [JsonPropertyName("has_more")]
    public bool HasMore { get; set; }

    [JsonPropertyName("findings")]
    public List<PromptInjectionFinding> Findings { get; set; } = [];

    /// <summary>
    /// How many passages the filter removed. Can exceed the number of findings, which is capped.
    /// </summary>
    [JsonPropertyName("redacted_count")]
    public int RedactedCount { get; set; }

    /// <summary>
    /// Gets what the units of the file count.
    /// </summary>
    [JsonIgnore]
    public FileReadUnit ParsedUnit => FileReadUnit.FromRuntimeName(this.Unit);
}