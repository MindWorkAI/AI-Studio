using AIStudio.Tools.Rust;

namespace AIStudio.Tools.Tables;

/// <summary>
/// What stands in a cell of a table, once its formulas are computed.
/// </summary>
/// <param name="Type">What the cell holds. For the result of a formula, this may be another type than that of its column, but never FORMULA.</param>
/// <param name="Text">What it holds, in the form TableCells gives a cell of this type; for a formula, its result.</param>
/// <param name="Formula">The formula with its exact result; null for any other cell.</param>
internal readonly record struct TableCell(TableColumnType Type, string Text, FormulaResult? Formula = null);