namespace AIStudio.Tools.Word;

/// <summary>
/// The Word formulas of an export, and how it went to make them.
/// </summary>
/// <param name="Outcome">How it went.</param>
/// <param name="Formulas">The Word formulas; none unless the outcome is CONVERTED.</param>
internal sealed record WordFormulaConversion(WordFormulaOutcome Outcome, WordFormulas Formulas);