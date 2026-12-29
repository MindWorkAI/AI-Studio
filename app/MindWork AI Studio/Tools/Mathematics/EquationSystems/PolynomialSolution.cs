using AIStudio.Tools.Mathematics.ExactMatrices;

using AngouriMath;

namespace AIStudio.Tools.Mathematics.EquationSystems;

/// <summary>
/// A solution of a system of polynomial equations, or one for each root of a polynomial.
/// </summary>
/// <param name="Values">The value of each unknown, in their order. With a root, they are polynomials of the unknown which is the root.</param>
/// <param name="Root">The unknown whose values only a polynomial describes, or null when all of them are written out.</param>
/// <param name="NonZeroValues">What must not be 0 for the free parameters of the solution, such as a divisor of an equation.</param>
public sealed record PolynomialSolution(IReadOnlyList<ExactFraction> Values, UnknownRoot? Root, IReadOnlyList<ExactPolynomial> NonZeroValues)
{
    /// <summary>
    /// The indices of a family of solutions, such as n in x = 2 * pi * n. Empty for a single solution.
    /// </summary>
    public IReadOnlyList<SolutionIndex> Indices { get; init; } = [];

    /// <summary>
    /// What else has to hold for the free parameters and the given variables, such as that a square root does not get negative.
    /// </summary>
    public IReadOnlyList<Entity> Conditions { get; init; } = [];
}