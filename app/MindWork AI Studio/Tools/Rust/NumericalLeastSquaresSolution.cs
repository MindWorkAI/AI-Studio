namespace AIStudio.Tools.Rust;

/// <summary>
/// The solution of a least squares problem as floating-point numbers.
/// </summary>
/// <param name="Values">The unknowns, in the order of the columns.</param>
/// <param name="Errors">How far each unknown is from the true one at most.</param>
/// <param name="Residual">The length of the difference between both sides of the equations.</param>
/// <param name="ResidualError">How far this length is from the true one at most.</param>
public sealed record NumericalLeastSquaresSolution(IReadOnlyList<double> Values, IReadOnlyList<double> Errors, double Residual, double ResidualError);