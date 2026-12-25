using System.Text.Json.Serialization;

namespace AIStudio.Tools.Rust;

/// <summary>
/// A cell of a table whose formulas the runtime computes, or the result of one of them.
/// </summary>
/// <param name="Kind">What the cell holds.</param>
/// <param name="Number">The number; null for any other kind.</param>
/// <param name="Text">The text or the formula; null for any other kind.</param>
/// <param name="Boolean">The boolean; null for any other kind.</param>
public sealed record SpreadsheetCell(
    SpreadsheetCellKind Kind,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] double? Number = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? Text = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] bool? Boolean = null)
{
    /// <summary>
    /// A cell which holds nothing.
    /// </summary>
    public static readonly SpreadsheetCell EMPTY = new(SpreadsheetCellKind.EMPTY);

    /// <summary>
    /// Whether the cell holds a value, i.e., one of the kinds which the result of a formula may have.
    /// </summary>
    [JsonIgnore]
    public bool IsValue => this.Kind switch
    {
        SpreadsheetCellKind.NUMBER => this.Number is not null,
        SpreadsheetCellKind.TEXT => this.Text is not null,
        SpreadsheetCellKind.BOOLEAN => this.Boolean is not null,
        _ => false,
    };

    /// <summary>
    /// A cell with a number.
    /// </summary>
    /// <param name="number">The number.</param>
    public static SpreadsheetCell Of(double number) => new(SpreadsheetCellKind.NUMBER, Number: number);

    /// <summary>
    /// A cell with a boolean.
    /// </summary>
    /// <param name="boolean">The boolean.</param>
    public static SpreadsheetCell Of(bool boolean) => new(SpreadsheetCellKind.BOOLEAN, Boolean: boolean);

    /// <summary>
    /// A cell with a text, or one which holds nothing when the text is empty.
    /// </summary>
    /// <param name="text">The text.</param>
    public static SpreadsheetCell OfText(string text) => text.Length == 0 ? EMPTY : new(SpreadsheetCellKind.TEXT, Text: text);

    /// <summary>
    /// A cell with a formula.
    /// </summary>
    /// <param name="formula">The formula, with its equals sign.</param>
    public static SpreadsheetCell OfFormula(string formula) => new(SpreadsheetCellKind.FORMULA, Text: formula);
}