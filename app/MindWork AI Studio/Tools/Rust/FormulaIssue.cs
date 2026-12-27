namespace AIStudio.Tools.Rust;

/// <summary>
/// Something which keeps the formulas of a table from being computed.
/// </summary>
/// <param name="Code">What is wrong.</param>
/// <param name="Cell">The cell of the formula; null for the name of an input value and for the table as a whole.</param>
/// <param name="Subject">What the issue is about, e.g., the name of a function, a reference, or an error value; empty when the code says it all.</param>
/// <param name="Character">The character of the formula at which it cannot be read, counted from 1, with its equals sign; null when unknown.</param>
/// <param name="RelatedCells">The other cells which are part of the issue, such as those of a circle.</param>
public sealed record FormulaIssue(FormulaIssueCode Code, SpreadsheetPosition? Cell, string Subject, int? Character, IReadOnlyList<SpreadsheetPosition> RelatedCells);