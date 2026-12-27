namespace AIStudio.Tools.Rust;

/// <summary>
/// A table whose formulas the runtime shall check and compute.
/// </summary>
/// <param name="Rows">The cells row by row. The first row holds the header.</param>
/// <param name="Inputs">The values which formulas use by their names.</param>
/// <param name="UsesDecimalComma">Whether the user writes numbers with a decimal comma. It matters for numbers within texts.</param>
public sealed record ComputeFormulasRequest(IReadOnlyList<IReadOnlyList<SpreadsheetCell>> Rows, IReadOnlyList<SpreadsheetInput> Inputs, bool UsesDecimalComma);