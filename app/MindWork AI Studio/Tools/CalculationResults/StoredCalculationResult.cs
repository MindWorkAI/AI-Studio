using System.Globalization;
using System.Text.Json.Serialization;

namespace AIStudio.Tools.CalculationResults;

/// <summary>
/// Names a calculation result which lies in a file next to its chat.
/// </summary>
/// <remarks>
/// The answer whose tools computed the result keeps this reference, so the result lives as long as its answer. The
/// reference names no path: where the file lies follows from the chat and the ID, also after somebody moved or copied
/// the chat. Nobody changes a reference once it is made, so copies of an answer may share it.
/// </remarks>
public sealed record StoredCalculationResult
{
    /// <summary>
    /// The ID of the result within its chat, see CalculationResultId.
    /// </summary>
    public string Id { get; set; } = string.Empty;

    /// <summary>
    /// The ID of the tool call which computed the result, to relate it to the trace of that call.
    /// </summary>
    public string ToolCallId { get; set; } = string.Empty;

    /// <summary>
    /// What the result is to that call, which may have several results.
    /// </summary>
    public string Name { get; set; } = string.Empty;

    /// <summary>
    /// The ID of the tool which computed the result.
    /// </summary>
    public string ToolId { get; set; } = string.Empty;

    /// <summary>
    /// The operation of the tool, as the model names it.
    /// </summary>
    public string Operation { get; set; } = string.Empty;

    /// <summary>
    /// What the result is.
    /// </summary>
    public CalculationResultKind Kind { get; set; }

    /// <summary>
    /// How many rows the result has, for a vector how many entries.
    /// </summary>
    public int RowCount { get; set; }

    /// <summary>
    /// How many columns the result has, for a vector 1.
    /// </summary>
    public int ColumnCount { get; set; }

    /// <summary>
    /// What the result is, in the words a model reads: its ID, its kind, and its size.
    /// </summary>
    [JsonIgnore]
    public string DescriptionForModel => this.Kind switch
    {
        CalculationResultKind.VECTOR => string.Create(CultureInfo.InvariantCulture, $"{this.Id} (vector with {this.RowCount} entries)"),
        CalculationResultKind.MATRIX => string.Create(CultureInfo.InvariantCulture, $"{this.Id} ({this.RowCount} x {this.ColumnCount} matrix)"),
        _ => this.Id,
    };
}