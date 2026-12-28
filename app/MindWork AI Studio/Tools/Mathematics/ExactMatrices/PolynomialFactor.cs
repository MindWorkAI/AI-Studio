namespace AIStudio.Tools.Mathematics.ExactMatrices;

/// <summary>
/// A factor of a polynomial of one unknown, whose roots differ from each other and from those of every other factor.
/// </summary>
/// <param name="Polynomial">The factor, whose coefficients have no common divisor among the integers.</param>
/// <param name="Multiplicity">How often it divides the polynomial.</param>
/// <param name="IsIrreducible">Whether it is certain that the factor cannot be taken apart any further with fractions of the variables as coefficients.</param>
public sealed record PolynomialFactor(ExactPolynomial Polynomial, int Multiplicity, bool IsIrreducible);