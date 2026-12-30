namespace AIStudio.Tools.Rust;

/// <summary>
/// Why a matrix has no numerical result, although the computation itself worked.
/// </summary>
/// <remarks>
/// UNKNOWN comes first on purpose, see ModelImageErrorCode. The runtime decides about each of the others, in
/// runtime/src/mathematics/linear_algebra.rs.
/// </remarks>
public enum NumericalFailure
{
    /// <summary>
    /// The runtime answered with a code this version does not know.
    /// </summary>
    UNKNOWN,

    /// <summary>
    /// The matrix has a result, or the runtime could not compute at all.
    /// </summary>
    NONE,

    /// <summary>
    /// No way led to a result which passed its check.
    /// </summary>
    NOT_VERIFIED,

    /// <summary>
    /// The result has numbers which are too large for floating-point numbers.
    /// </summary>
    OUT_OF_RANGE,
}