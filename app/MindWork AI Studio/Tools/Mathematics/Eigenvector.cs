namespace AIStudio.Tools.Mathematics;

/// <summary>
/// An eigenvector as the model reads it.
/// </summary>
/// <param name="Entries">The entries in plain syntax. For the roots of a polynomial, these are polynomials of the same variable, which stands for the root.</param>
/// <param name="Decimals">The decimals of the entries: a single list, or for the roots of a polynomial, one list for each root. Empty with variables, and for a polynomial without formulas for its roots.</param>
/// <param name="RoundedDecimals">The same decimals with MathLimits.ROUNDED_DIGITS significant digits at most.</param>
/// <param name="HasWholeNumbersOnly">Whether the entries are whole numbers, or complex ones made of them, so that the decimals tell nothing new.</param>
public sealed record Eigenvector(IReadOnlyList<string> Entries, IReadOnlyList<IReadOnlyList<string>> Decimals, IReadOnlyList<IReadOnlyList<string>> RoundedDecimals, bool HasWholeNumbersOnly);