using System.Text.Json.Serialization;

namespace AIStudio.Tools;

// ReSharper disable UnusedAutoPropertyAccessor.Global
// ReSharper disable ClassNeverInstantiated.Global
public sealed class ContentStreamPartEndDetails
{
    /// <summary>
    /// Whether the app received all of the part it asked for.
    /// </summary>
    [JsonPropertyName("is_complete")]
    public bool IsComplete { get; set; }

    /// <summary>
    /// The unit at which an incomplete part goes on, or null for a file without units.
    /// </summary>
    [JsonPropertyName("resume_unit")]
    public int? ResumeUnit { get; set; }

    /// <summary>
    /// The sheet of a workbook in which an incomplete part goes on, by the name the facts give it, or null for any other file.
    /// </summary>
    [JsonPropertyName("resume_sheet")]
    public string? ResumeSheet { get; set; }

    /// <summary>
    /// Whether the file holds more content behind what the app received.
    /// </summary>
    [JsonPropertyName("more_follows")]
    public bool MoreFollows { get; set; }

    /// <summary>
    /// The last unit of the file, once the runtime knows it.
    /// </summary>
    [JsonPropertyName("last_unit")]
    public int? LastUnit { get; set; }
}