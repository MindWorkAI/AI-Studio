using System.Text.Json.Serialization;

namespace AIStudio.Tools.FileReading;

// ReSharper disable UnusedAutoPropertyAccessor.Global
// ReSharper disable ClassNeverInstantiated.Global

/// <summary>
/// A name which a workbook defines, e.g., for the cell with an interest rate, as the runtime sends it.
/// </summary>
public sealed class FileDefinedName
{
    /// <summary>
    /// The name, as the prompt injection filter left it.
    /// </summary>
    [JsonPropertyName("name")]
    public string Name { get; set; } = string.Empty;

    /// <summary>
    /// What the name stands for, usually a cell of a sheet, such as Inputs!$B$2, but also a value or a formula.
    /// </summary>
    [JsonPropertyName("target")]
    public string Target { get; set; } = string.Empty;
}