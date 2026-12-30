namespace AIStudio.Tools.Rust;

/// <summary>
/// The singular value decomposition of a matrix as floating-point numbers: the matrix is Left times the diagonal matrix of the values times the transpose of Right.
/// </summary>
/// <param name="Values">The singular values, beginning with the largest one. There are as many as the matrix has rows or columns, whichever are fewer.</param>
/// <param name="Error">How far each singular value is from the true one at most.</param>
/// <param name="Rank">How many singular values are larger than their error, i.e., the rank as far as anybody can tell.</param>
/// <param name="Groups">The positions of the singular values which cannot be told apart, see NumericalEigenvalues.</param>
/// <param name="Condition">The condition number; null for a matrix whose entries may all be zero.</param>
/// <param name="Left">The left singular vectors as columns; null when nobody asked for the vectors.</param>
/// <param name="Right">The right singular vectors as columns; null when nobody asked for the vectors.</param>
/// <param name="VectorErrors">How long the difference between both singular vectors of a value and the true ones is at most, or null when nobody can tell, as within a group.</param>
public sealed record NumericalSingularValues(IReadOnlyList<double> Values, double Error, int Rank, IReadOnlyList<IReadOnlyList<int>> Groups, NumericalCondition? Condition, NumericalMatrix? Left, NumericalMatrix? Right, IReadOnlyList<double?> VectorErrors);