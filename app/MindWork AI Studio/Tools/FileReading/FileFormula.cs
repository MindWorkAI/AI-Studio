using System.Text.Json.Serialization;

namespace AIStudio.Tools.FileReading;

// ReSharper disable UnusedAutoPropertyAccessor.Global
// ReSharper disable ClassNeverInstantiated.Global

/// <summary>
/// A formula of a sheet, together with the cells below it into which it was copied, as the runtime sends it.
/// </summary>
public sealed class FileFormula
{
    /// <summary>
    /// The letters of the column.
    /// </summary>
    [JsonPropertyName("column")]
    public string Column { get; set; } = string.Empty;

    /// <summary>
    /// The row of the first cell, counted from 1.
    /// </summary>
    [JsonPropertyName("first_row")]
    public int FirstRow { get; set; }

    /// <summary>
    /// The row of the last cell, which is the first one for a formula nobody copied downwards.
    /// </summary>
    [JsonPropertyName("last_row")]
    public int LastRow { get; set; }

    /// <summary>
    /// The formula of the first cell in the English notation, with its equals sign. Those below differ from it only by
    /// what copying a formula downwards changes.
    /// </summary>
    [JsonPropertyName("formula")]
    public string Formula { get; set; } = string.Empty;

    /// <summary>
    /// The same formula without the cells below a row.
    /// </summary>
    /// <param name="lastRow">The last row it may reach.</param>
    public FileFormula UpTo(int lastRow) => this.LastRow <= lastRow ? this : new() { Column = this.Column, FirstRow = this.FirstRow, LastRow = lastRow, Formula = this.Formula };
}