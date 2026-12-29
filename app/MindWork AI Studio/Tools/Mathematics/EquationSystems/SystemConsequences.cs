using AIStudio.Tools.Mathematics.ExactMatrices;

namespace AIStudio.Tools.Mathematics.EquationSystems;

/// <summary>
/// What follows from the equations of a system, and is easier to solve than they are.
/// </summary>
/// <param name="Equations">Further polynomials which every solution makes 0. The number 1 says that there is no solution.</param>
/// <param name="Values">When the first of the polynomials has only one unknown: the others, expressed by it. Empty when that is not possible.</param>
/// <param name="NonZeroValues">What was divided by. With given variables, all of this holds only where none of these is 0.</param>
public sealed record SystemConsequences(IReadOnlyList<ExactPolynomial> Equations, IReadOnlyDictionary<int, ExactFraction> Values, IReadOnlyList<ExactPolynomial> NonZeroValues);