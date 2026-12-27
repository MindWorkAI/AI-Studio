using System.Text.Json.Serialization;

using AIStudio.Tools.FileReading;

namespace AIStudio.Tools;

// ReSharper disable UnusedAutoPropertyAccessor.Global
// ReSharper disable ClassNeverInstantiated.Global

/// <summary>
/// The formulas behind the rows of a workbook. The runtime sends this only when the app asks for them, see
/// FilePartRequest.WithFormulas, and only when these rows hold any.
/// </summary>
public sealed class ContentStreamFormulasMetadata : ContentStreamSseMetadata
{
    [JsonPropertyName("Formulas")]
    public FileFormulas? Formulas { get; set; }
}