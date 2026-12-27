using System.Text.Json.Serialization;

using AIStudio.Tools.Security;

namespace AIStudio.Tools.FileReading;

// ReSharper disable UnusedAutoPropertyAccessor.Global
// ReSharper disable ClassNeverInstantiated.Global

/// <summary>
/// What a search of a file found, as the runtime sends it: the facts about the file, the hits, and where a search goes on.
/// </summary>
/// <remarks>
/// The runtime compares the phrases with the text as the file holds it, before its prompt injection filter. Only the
/// excerpts of the hits and the names of the sheets leave it, and both passed the filter, whose findings come along.
/// Positions count UTF-16 code units of the text before the filter.
/// </remarks>
public sealed class FileTextSearchResponse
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
    /// The names of the sheets of a workbook, as the prompt injection filter left them, or null for any other file.
    /// </summary>
    [JsonPropertyName("sheet_names")]
    public List<string>? SheetNames { get; set; }

    /// <summary>
    /// The hits in the order of the file. One more than the app asked for, when the search stopped in front of it: that one
    /// only tells where the next search goes on.
    /// </summary>
    [JsonPropertyName("hits")]
    public List<FileTextSearchHit> Hits { get; set; } = [];

    /// <summary>
    /// The ranges of units searched, one for each sheet of a workbook, in the order of the file.
    /// </summary>
    [JsonPropertyName("searched")]
    public List<FileTextSearchRange> Searched { get; set; } = [];

    /// <summary>
    /// Where a search goes on which ran out of time, or null.
    /// </summary>
    [JsonPropertyName("resume")]
    public FileTextSearchResume? Resume { get; set; }

    /// <summary>
    /// Whether the search stopped before the end of the part to answer in time.
    /// </summary>
    [JsonPropertyName("ran_out_of_time")]
    public bool RanOutOfTime { get; set; }

    /// <summary>
    /// Whether the file holds content behind the part, when the search was asked for a range.
    /// </summary>
    [JsonPropertyName("more_follows")]
    public bool MoreFollows { get; set; }

    /// <summary>
    /// The pages which could not be read, and so were not searched.
    /// </summary>
    [JsonPropertyName("failed_pages")]
    public List<int> FailedPages { get; set; } = [];

    /// <summary>
    /// The format the runtime identified by looking at the content, when it contradicts the extension of the file.
    /// </summary>
    [JsonPropertyName("detected_format")]
    public string? DetectedFormat { get; set; }

    [JsonPropertyName("findings")]
    public List<PromptInjectionFinding> Findings { get; set; } = [];

    /// <summary>
    /// How many passages the filter removed from the excerpts and the names of the sheets. Can exceed the number of
    /// findings, which is capped.
    /// </summary>
    [JsonPropertyName("redacted_count")]
    public int RedactedCount { get; set; }

    /// <summary>
    /// Gets what the units of the file count.
    /// </summary>
    [JsonIgnore]
    public FileReadUnit ParsedUnit => FileReadUnit.FromRuntimeName(this.Unit);
}