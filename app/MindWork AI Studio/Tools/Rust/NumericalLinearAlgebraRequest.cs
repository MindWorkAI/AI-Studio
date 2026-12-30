namespace AIStudio.Tools.Rust;

/// <summary>
/// A computation with a large matrix, which the runtime shall carry out.
/// </summary>
/// <param name="Operation">What to compute.</param>
/// <param name="Matrix">The matrix.</param>
/// <param name="RightSide">The right side of the equations as a matrix with one column, for least squares only.</param>
/// <param name="WithVectors">Whether the answer shall have the eigenvectors or singular vectors, too. They are far larger than everything else.</param>
public sealed record NumericalLinearAlgebraRequest(NumericalLinearAlgebraOperation Operation, NumericalMatrix Matrix, NumericalMatrix? RightSide = null, bool WithVectors = false);