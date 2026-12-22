using System.Text.Json.Serialization;

namespace AIStudio.Tools.FileReading;

// ReSharper disable UnusedAutoPropertyAccessor.Global
// ReSharper disable ClassNeverInstantiated.Global

/// <summary>
/// A hit of a search of a file, as the runtime sends it: one or more matches close together, with the text around them.
/// </summary>
public sealed class FileTextSearchHit
{
    /// <summary>
    /// The line, page, slide, or row of the hit, or null in a file without units, such as a web page.
    /// </summary>
    [JsonPropertyName("unit")]
    public int? Unit { get; set; }

    /// <summary>
    /// The sheet of a row, by the name the facts about the file give it, or null for any other unit.
    /// </summary>
    [JsonPropertyName("sheet")]
    public string? Sheet { get; set; }

    /// <summary>
    /// Where the excerpt starts, in UTF-16 code units from the start of the unit, or of the file without units.
    /// </summary>
    [JsonPropertyName("start")]
    public int Start { get; set; }

    /// <summary>
    /// Where the last match of the hit ends, counted as Start.
    /// </summary>
    [JsonPropertyName("end")]
    public int End { get; set; }

    /// <summary>
    /// The text around the matches, as the prompt injection filter left it, with an ellipsis where the unit goes on.
    /// </summary>
    [JsonPropertyName("excerpt")]
    public string Excerpt { get; set; } = string.Empty;

    /// <summary>
    /// The phrases the hit holds, by their position among the phrases searched for.
    /// </summary>
    [JsonPropertyName("phrase_indexes")]
    public List<int> PhraseIndexes { get; set; } = [];

    /// <summary>
    /// How many characters of its unit a search skips which goes on in front of this hit: up to the start of its excerpt,
    /// but past every match of the hit before in the same unit.
    /// </summary>
    [JsonPropertyName("resume_skip_characters")]
    public int ResumeSkipCharacters { get; set; }
}