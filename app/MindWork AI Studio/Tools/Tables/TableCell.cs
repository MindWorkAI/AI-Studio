using AIStudio.Tools.Rust;

namespace AIStudio.Tools.Tables;

/// <summary>
/// What stands in a cell of a table, once its formulas are computed.
/// </summary>
/// <param name="Type">What the cell holds. For the result of a formula, this may be another type than that of its column, but never FORMULA.</param>
/// <param name="Text">What it holds, in the form TableCells gives a cell of this type; for a formula, its result.</param>
/// <param name="Formula">The formula with its exact result; null for any other cell.</param>
/// <param name="Format">How a spreadsheet shows the number in it; null for no number, and for one without a format.</param>
internal readonly record struct TableCell(TableColumnType Type, string Text, FormulaResult? Formula = null, TableNumberFormat? Format = null)
{
    /// <summary>
    /// What the cell holds, with a computed number rounded to the decimals of its format, for a place which knows no formats.
    /// </summary>
    /// <remarks>
    /// Only a computed number has digits which nobody asked for. One which somebody wrote stays as it is, since it may be a
    /// measured value.
    /// </remarks>
    public string RoundedText => this.Format is { } format && this.Formula?.Value.Number is { } number ? format.Round(number) : this.Text;
}