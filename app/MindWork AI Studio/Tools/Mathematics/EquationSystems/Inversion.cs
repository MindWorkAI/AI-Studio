using AIStudio.Tools.Mathematics.ExactMatrices;

using AngouriMath;

namespace AIStudio.Tools.Mathematics.EquationSystems;

/// <summary>
/// What an equation says about the part which has all of its unknowns, such as x + y = pi / 6 + 2 * pi * n for sin(x + y) = 1/2.
/// </summary>
/// <param name="Inner">The part with the unknowns.</param>
/// <param name="Members">The values it takes. None at all when the equation never holds.</param>
/// <param name="NonZeroValues">What must not be 0 for these values, such as cos(a) for cos(a + x) + cos(a - x) = 0, which otherwise holds for every x.</param>
public sealed record Inversion(Entity Inner, IReadOnlyList<SolutionMember> Members, IReadOnlyList<ExactPolynomial> NonZeroValues);