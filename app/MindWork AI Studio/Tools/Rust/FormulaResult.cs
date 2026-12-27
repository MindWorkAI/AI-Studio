namespace AIStudio.Tools.Rust;

/// <summary>
/// A formula which the runtime computed.
/// </summary>
/// <param name="Cell">Where the formula stands.</param>
/// <param name="Formula">The formula in the notation of an Excel file, without an equals sign.</param>
/// <param name="Value">Its result.</param>
public sealed record FormulaResult(SpreadsheetPosition Cell, string Formula, SpreadsheetCell Value);