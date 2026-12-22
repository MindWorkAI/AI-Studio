using System.Text.Json.Serialization;

namespace AIStudio.Tools.FileReading;

// ReSharper disable UnusedAutoPropertyAccessor.Global
// ReSharper disable ClassNeverInstantiated.Global

/// <summary>
/// Why the runtime made no outline of a file, as it sends it with a failed request.
/// </summary>
public sealed class FileOutlineFailureResponse
{
    [JsonPropertyName("code")]
    public string? Code { get; set; }

    [JsonPropertyName("message")]
    public string? Message { get; set; }

    /// <summary>
    /// The format the runtime identified by looking at the content, e.g. when it has no outline.
    /// </summary>
    [JsonPropertyName("detected_format")]
    public string? DetectedFormat { get; set; }

    /// <summary>
    /// Gets the parsed failure code, or UNKNOWN for a code this version does not know.
    /// </summary>
    [JsonIgnore]
    public FileExtractionErrorCode ParsedCode => Enum.TryParse<FileExtractionErrorCode>(this.Code, ignoreCase: true, out var parsedCode) ? parsedCode : FileExtractionErrorCode.UNKNOWN;
}