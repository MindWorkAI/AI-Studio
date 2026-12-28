namespace AIStudio.Tools.Mathematics;

/// <summary>
/// How many solutions a system of linear equations has.
/// </summary>
public enum SolutionCount
{
    /// <summary>
    /// The equations contradict each other.
    /// </summary>
    NONE,

    /// <summary>
    /// Every unknown has a single value.
    /// </summary>
    ONE,

    /// <summary>
    /// At least one unknown may have any value.
    /// </summary>
    INFINITELY_MANY,
}