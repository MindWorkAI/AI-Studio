namespace AIStudio.Tools.Tables;

/// <summary>
/// A value which the formulas of a table use by its name, and which the user can change in the file, e.g., an interest rate.
/// </summary>
/// <param name="Name">The name.</param>
/// <param name="Type">What the value is, but no formula.</param>
/// <param name="Value">The value, in the form TableCells gives a cell of that type.</param>
internal sealed record TableInput(string Name, TableColumnType Type, string Value);