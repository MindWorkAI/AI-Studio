using System.Text.Json.Serialization;

namespace AIStudio.Tools.FileReading;

// ReSharper disable UnusedAutoPropertyAccessor.Global
// ReSharper disable ClassNeverInstantiated.Global

/// <summary>
/// Where a search of a file goes on which stopped before the end of its part to answer in time, as the runtime sends it.
/// </summary>
public sealed class FileTextSearchResume
{
    /// <summary>
    /// The unit to go on at, or null in a file without units.
    /// </summary>
    [JsonPropertyName("from")]
    public int? From { get; set; }

    /// <summary>
    /// The sheet of the unit, by the name the facts about the file give it, or null for any other file.
    /// </summary>
    [JsonPropertyName("sheet")]
    public string? Sheet { get; set; }

    /// <summary>
    /// How many characters at the start of the unit were searched already, see FilePartRequest.SkipCharacters.
    /// </summary>
    [JsonPropertyName("skip_characters")]
    public int SkipCharacters { get; set; }
}