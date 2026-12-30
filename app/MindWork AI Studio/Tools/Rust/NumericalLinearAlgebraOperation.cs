namespace AIStudio.Tools.Rust;

/// <summary>
/// What the runtime computes with a matrix.
/// </summary>
public enum NumericalLinearAlgebraOperation
{
    /// <summary>
    /// The eigenvalues and eigenvectors of a matrix with as many rows as columns.
    /// </summary>
    EIGENVALUES,

    /// <summary>
    /// The singular value decomposition and the condition number of a real matrix.
    /// </summary>
    SINGULAR_VALUES,

    /// <summary>
    /// The solution of an overdetermined system of real equations with the smallest residual.
    /// </summary>
    LEAST_SQUARES,
}