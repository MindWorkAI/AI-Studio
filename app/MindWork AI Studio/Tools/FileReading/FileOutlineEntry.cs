using System.Text.Json.Serialization;

namespace AIStudio.Tools.FileReading;

// ReSharper disable UnusedAutoPropertyAccessor.Global
// ReSharper disable ClassNeverInstantiated.Global

/// <summary>
/// An entry of the outline of a file, such as a heading, a bookmark of a PDF, or a sheet of a workbook.
/// </summary>
public sealed class FileOutlineEntry
{
    /// <summary>
    /// The title, as the prompt injection filter left it. The name of a sheet is the one by which FilePartRequest.Sheet takes it.
    /// </summary>
    [JsonPropertyName("title")]
    public string Title { get; set; } = string.Empty;

    /// <summary>
    /// How deep the entry lies, from 1 for the top.
    /// </summary>
    [JsonPropertyName("level")]
    public int Level { get; set; } = 1;

    /// <summary>
    /// The unit where the entry starts, counted as FileOutlineResponse.Unit says, or null when the file does not tell.
    /// </summary>
    [JsonPropertyName("first_unit")]
    public int? FirstUnit { get; set; }

    /// <summary>
    /// The unit where the entry ends, where the runtime knows it, such as the last row with content of a sheet.
    /// </summary>
    [JsonPropertyName("last_unit")]
    public int? LastUnit { get; set; }

    /// <summary>
    /// How many cells of a sheet hold a formula, or null when nobody asked for it or the runtime could not count them, see
    /// RustService.CountWorkbookContentAsync.
    /// </summary>
    [JsonPropertyName("formula_count")]
    public int? FormulaCount { get; set; }
}