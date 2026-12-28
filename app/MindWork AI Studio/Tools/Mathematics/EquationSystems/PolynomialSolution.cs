using AIStudio.Tools.Mathematics.ExactMatrices;

namespace AIStudio.Tools.Mathematics.EquationSystems;

/// <summary>
/// A solution of a system of polynomial equations, or one for each root of a polynomial.
/// </summary>
/// <param name="Values">The value of each unknown, in their order. With a root, they are polynomials of the unknown which is the root.</param>
/// <param name="Root">The unknown whose values only a polynomial describes, or null when all of them are written out.</param>
public sealed record PolynomialSolution(IReadOnlyList<ExactFraction> Values, UnknownRoot? Root);