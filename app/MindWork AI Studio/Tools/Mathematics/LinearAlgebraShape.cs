namespace AIStudio.Tools.Mathematics;

/// <summary>
/// What the result of a computation with vectors or matrices is.
/// </summary>
public enum LinearAlgebraShape
{
    /// <summary>
    /// There is no value, such as when a system of equations has no solution.
    /// </summary>
    NONE,

    /// <summary>
    /// A single expression.
    /// </summary>
    NUMBER,

    /// <summary>
    /// A list of entries.
    /// </summary>
    VECTOR,

    /// <summary>
    /// Rows of entries, all of the same length.
    /// </summary>
    MATRIX,
}