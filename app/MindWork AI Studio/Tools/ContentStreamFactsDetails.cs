using System.Text.Json.Serialization;

namespace AIStudio.Tools;

// ReSharper disable UnusedAutoPropertyAccessor.Global
// ReSharper disable ClassNeverInstantiated.Global
public sealed class ContentStreamFactsDetails
{
    /// <summary>
    /// The format the runtime reads the file as, such as "pdf" or "csv".
    /// </summary>
    [JsonPropertyName("format")]
    public string? Format { get; set; }

    /// <summary>
    /// What a part of the file counts, in the wire format of the runtime, such as "estimated_page".
    /// </summary>
    [JsonPropertyName("unit")]
    public string? Unit { get; set; }

    /// <summary>
    /// How many units the file holds, where the runtime knows that without reading the file to its end.
    /// </summary>
    [JsonPropertyName("unit_count")]
    public int? UnitCount { get; set; }

    /// <summary>
    /// The names of the sheets of a workbook, as the prompt injection filter left them.
    /// </summary>
    [JsonPropertyName("sheet_names")]
    public List<string>? SheetNames { get; set; }
}