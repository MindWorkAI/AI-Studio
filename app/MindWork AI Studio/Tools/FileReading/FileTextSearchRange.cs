using System.Text.Json.Serialization;

namespace AIStudio.Tools.FileReading;

// ReSharper disable UnusedAutoPropertyAccessor.Global
// ReSharper disable ClassNeverInstantiated.Global

/// <summary>
/// A range of units which a search of a file searched, as the runtime sends it.
/// </summary>
public sealed class FileTextSearchRange
{
    /// <summary>
    /// The sheet of a workbook, by the name the facts about the file give it, or null for any other file.
    /// </summary>
    [JsonPropertyName("sheet")]
    public string? Sheet { get; set; }

    [JsonPropertyName("from")]
    public int From { get; set; }

    [JsonPropertyName("to")]
    public int To { get; set; }
}