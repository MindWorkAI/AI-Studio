namespace AIStudio.Tools.Rust;

/// <summary>
/// The result of a least squares problem.
/// </summary>
/// <param name="Rank">The rank of the matrix, as far as anybody can tell.</param>
/// <param name="Solution">The solution, or null when infinitely many fit equally well, since the rank is smaller than the number of columns.</param>
public sealed record NumericalLeastSquares(int Rank, NumericalLeastSquaresSolution? Solution);