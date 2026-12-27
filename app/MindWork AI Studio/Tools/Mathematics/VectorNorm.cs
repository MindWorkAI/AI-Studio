namespace AIStudio.Tools.Mathematics;

/// <summary>
/// How the length of a vector is measured.
/// </summary>
public enum VectorNorm
{
    /// <summary>
    /// The square root of the sum of the squares, i.e., the usual length.
    /// </summary>
    EUCLIDEAN = 0,

    /// <summary>
    /// The sum of the absolute values.
    /// </summary>
    MANHATTAN,

    /// <summary>
    /// The largest absolute value.
    /// </summary>
    MAXIMUM,
}