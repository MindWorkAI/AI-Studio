namespace AIStudio.Tools.Mathematics;

/// <summary>
/// An eigenvalue of a matrix as the model reads it, or several of them which are the roots of the same polynomial.
/// </summary>
/// <param name="Text">The eigenvalue in plain syntax, or the polynomial whose roots all of these eigenvalues are.</param>
/// <param name="Latex">The same as LaTeX.</param>
/// <param name="IsRootOf">Whether the text is a polynomial.</param>
/// <param name="Multiplicity">How often each of the eigenvalues is a root of the characteristic polynomial.</param>
public sealed record Eigenvalue(string Text, string Latex, bool IsRootOf, int Multiplicity)
{
    /// <summary>
    /// The decimals, one for each root of a polynomial; empty for a whole number, with variables, and for a polynomial without formulas for its roots.
    /// </summary>
    public IReadOnlyList<string> Decimals { get; init; } = [];

    /// <summary>
    /// Independent eigenvectors which belong to the eigenvalue, or to each root of the polynomial, as many as there are; null when nobody asked for them.
    /// </summary>
    public IReadOnlyList<Eigenvector>? Vectors { get; init; }
}