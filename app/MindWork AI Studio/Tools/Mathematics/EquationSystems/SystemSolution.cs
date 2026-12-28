using AngouriMath;

namespace AIStudio.Tools.Mathematics.EquationSystems;

/// <summary>
/// A solution of a system of equations, or a family of them.
/// </summary>
/// <param name="Values">The value of each unknown, in the order of the unknowns. It may contain given variables, free parameters, and indices.</param>
/// <param name="Indices">The indices of a family, or none for a single solution.</param>
public sealed record SystemSolution(IReadOnlyList<Entity> Values, IReadOnlyList<SolutionIndex> Indices)
{
    /// <summary>
    /// The polynomial for whose roots the solution holds, or null when its values are written out.
    /// </summary>
    public SystemRoots? Roots { get; init; }

    /// <summary>
    /// How many free parameters the solution has.
    /// </summary>
    public int FreeParameterCount { get; init; }

    /// <summary>
    /// For which values of the free parameters the solution holds, or null when it always does.
    /// </summary>
    public Entity? Condition { get; init; }
}