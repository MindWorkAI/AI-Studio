using System.Text.Json.Serialization;

using AIStudio.Tools.Tables;

namespace AIStudio.Tools.Rust;

/// <summary>
/// Where a cell is in a table whose formulas the runtime computes.
/// </summary>
/// <param name="Row">The number of its row, counted from 1, which is the header.</param>
/// <param name="Column">The number of its column, counted from 1.</param>
public readonly record struct SpreadsheetPosition(int Row, int Column)
{
    /// <summary>
    /// The name of the cell in a formula, e.g., C7.
    /// </summary>
    [JsonIgnore]
    public string Name => $"{WorkbookCells.ColumnNameOf(this.Column - 1)}{this.Row}";
}