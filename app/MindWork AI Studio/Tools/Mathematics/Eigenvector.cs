namespace AIStudio.Tools.Mathematics;

/// <summary>
/// An eigenvector as the model reads it.
/// </summary>
/// <param name="Entries">The entries in plain syntax. For the roots of a polynomial, these are polynomials of the same variable, which stands for the root.</param>
/// <param name="Decimals">The decimals of the entries; for the roots of a polynomial, one list for each root. Empty for whole numbers, with variables, and for a polynomial without formulas for its roots.</param>
public sealed record Eigenvector(IReadOnlyList<string> Entries, IReadOnlyList<IReadOnlyList<string>> Decimals);