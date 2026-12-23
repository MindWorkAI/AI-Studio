using System.Text.Json.Serialization;

namespace AIStudio.Tools;

// ReSharper disable UnusedAutoPropertyAccessor.Global
// ReSharper disable ClassNeverInstantiated.Global

/// <summary>
/// What the runtime knows about a file ahead of its content. It sends this only when the app asks for a part of a file,
/// see RustService.ReadFilePartAsync.
/// </summary>
public sealed class ContentStreamFactsMetadata : ContentStreamSseMetadata
{
    [JsonPropertyName("Facts")]
    public ContentStreamFactsDetails? Facts { get; set; }
}