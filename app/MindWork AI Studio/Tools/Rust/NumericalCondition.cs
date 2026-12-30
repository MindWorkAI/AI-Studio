namespace AIStudio.Tools.Rust;

/// <summary>
/// The condition number of a matrix, i.e., its largest singular value divided by its smallest one.
/// </summary>
/// <param name="Value">The condition number, or the least it can be when nothing tells the matrix from one whose smallest singular value is zero.</param>
/// <param name="Error">How far the condition number is from the true one at most, or null when it is only the least it can be.</param>
public sealed record NumericalCondition(double Value, double? Error);