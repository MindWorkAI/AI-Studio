using AIStudio.Tools.Mathematics.ExactMatrices;

namespace AIStudio.Tools.Mathematics.EquationSystems;

/// <summary>
/// One of the cases a system of equations falls into, such as x = 1 for (x - 1) * (x - y) = 0. Its solutions are those of all cases together.
/// </summary>
/// <param name="Equations">What still has to be 0.</param>
/// <param name="Values">The unknowns which are solved for already. Their values may contain the others, but only in the numerator.</param>
public sealed record SystemCase(IReadOnlyList<ExactPolynomial> Equations, IReadOnlyDictionary<int, ExactFraction> Values)
{
    /// <summary>
    /// The same case before the first unknown became a free parameter, or null when none is one.
    /// </summary>
    public SystemCase? Origin { get; init; }
}