namespace AIStudio.Tools.Rust;

/// <summary>
/// A value which formulas use by its name.
/// </summary>
/// <param name="Name">The name.</param>
/// <param name="Value">The value, which is no formula.</param>
public sealed record SpreadsheetInput(string Name, SpreadsheetCell Value);