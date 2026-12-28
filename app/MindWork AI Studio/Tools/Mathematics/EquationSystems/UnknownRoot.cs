using AIStudio.Tools.Mathematics.ExactMatrices;

namespace AIStudio.Tools.Mathematics.EquationSystems;

/// <summary>
/// An unknown which stands for each root of a polynomial.
/// </summary>
/// <param name="Unknown">The position of the unknown in the ring.</param>
/// <param name="Polynomial">The polynomial, whose roots are different.</param>
public sealed record UnknownRoot(int Unknown, ExactPolynomial Polynomial);