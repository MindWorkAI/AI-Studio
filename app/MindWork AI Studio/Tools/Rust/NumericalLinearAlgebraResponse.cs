namespace AIStudio.Tools.Rust;

/// <summary>
/// The result of a computation with a large matrix, or why there is none.
/// </summary>
/// <param name="Success">Whether the runtime could compute. The matrix may have no result all the same.</param>
/// <param name="Message">Why it could not, for the log.</param>
/// <param name="Failure">Why the matrix has no result, although the runtime could compute.</param>
/// <param name="Eigenvalues">The result of EIGENVALUES.</param>
/// <param name="SingularValues">The result of SINGULAR_VALUES.</param>
/// <param name="LeastSquares">The result of LEAST_SQUARES.</param>
public sealed record NumericalLinearAlgebraResponse(bool Success, string Message, NumericalFailure Failure = NumericalFailure.NONE, NumericalEigenvalues? Eigenvalues = null, NumericalSingularValues? SingularValues = null, NumericalLeastSquares? LeastSquares = null)
{
    /// <summary>
    /// The answer when the runtime could not be asked.
    /// </summary>
    /// <param name="message">Why it could not.</param>
    public static NumericalLinearAlgebraResponse Failed(string message) => new(false, message);
}