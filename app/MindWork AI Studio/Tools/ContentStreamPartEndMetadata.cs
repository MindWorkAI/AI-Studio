using System.Text.Json.Serialization;

namespace AIStudio.Tools;

// ReSharper disable UnusedAutoPropertyAccessor.Global
// ReSharper disable ClassNeverInstantiated.Global

/// <summary>
/// How a part of a file ended. The runtime sends this only when the app asks for a part of a file, see
/// RustService.ReadFilePartAsync.
/// </summary>
public sealed class ContentStreamPartEndMetadata : ContentStreamSseMetadata
{
    [JsonPropertyName("PartEnd")]
    public ContentStreamPartEndDetails? PartEnd { get; set; }
}