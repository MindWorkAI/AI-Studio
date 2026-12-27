using System.Text.Json.Serialization;

namespace AIStudio.Tools.FileReading;

// ReSharper disable UnusedAutoPropertyAccessor.Global
// ReSharper disable ClassNeverInstantiated.Global

/// <summary>
/// Why the runtime did not search a file, as it sends it with a failed request.
/// </summary>
public sealed class FileTextSearchFailureResponse
{
    [JsonPropertyName("code")]
    public string? Code { get; set; }

    [JsonPropertyName("message")]
    public string? Message { get; set; }

    /// <summary>
    /// The format the runtime identified by looking at the content, when it contradicts the extension of the file.
    /// </summary>
    [JsonPropertyName("detected_format")]
    public string? DetectedFormat { get; set; }

    /// <summary>
    /// What the units of the file count, in the wire format of the runtime, when the part starts behind the end of the file.
    /// </summary>
    [JsonPropertyName("unit")]
    public string? Unit { get; set; }

    /// <summary>
    /// The last unit of the file, when the part starts behind it.
    /// </summary>
    [JsonPropertyName("last_unit")]
    public int? LastUnit { get; set; }

    /// <summary>
    /// Gets the parsed failure code, or UNKNOWN for a code this version does not know.
    /// </summary>
    [JsonIgnore]
    public FileExtractionErrorCode ParsedCode => Enum.TryParse<FileExtractionErrorCode>(this.Code, ignoreCase: true, out var parsedCode) ? parsedCode : FileExtractionErrorCode.UNKNOWN;
}