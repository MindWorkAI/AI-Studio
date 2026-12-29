using AngouriMath;

namespace AIStudio.Tools.Mathematics.EquationSystems;

/// <summary>
/// What the tool found out about the solutions of a system of equations.
/// </summary>
/// <param name="Solutions">The solutions. When there is none and the answer is complete, the system has none.</param>
/// <param name="IsComplete">Whether these are all solutions.</param>
/// <param name="Verification">How the solutions were checked, together with whether there are others.</param>
public sealed record SystemSolutions(IReadOnlyList<SystemSolution> Solutions, bool IsComplete, SymbolicVerification Verification)
{
    /// <summary>
    /// The answer for a system which none of the methods solves.
    /// </summary>
    public static readonly SystemSolutions UNDECIDED = new([], false, SymbolicVerification.NOT_POSSIBLE);

    /// <summary>
    /// For which values of the given variables all of this holds, or null when it always does.
    /// </summary>
    public Entity? Condition { get; init; }

    /// <summary>
    /// The names of the parameters in the solutions which stand for any number.
    /// </summary>
    public IReadOnlyList<string> FreeParameters { get; init; } = [];
}