using AIStudio.Tools.Mathematics.ExactMatrices;

namespace AIStudio.Tools.Mathematics.EquationSystems;

/// <summary>
/// What PolynomialSystemSolver found out about a system.
/// </summary>
/// <param name="Solutions">The solutions.</param>
/// <param name="IsComplete">Whether there are no others.</param>
/// <param name="NonZeroValues">What was divided by. With given variables, the answer holds only where none of these is 0.</param>
public sealed record PolynomialSolutions(IReadOnlyList<PolynomialSolution> Solutions, bool IsComplete, IReadOnlyList<ExactPolynomial> NonZeroValues);