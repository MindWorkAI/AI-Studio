namespace AIStudio.Tools.Mathematics;

/// <summary>
/// A product of two matrices which still has to be checked.
/// </summary>
/// <param name="Left">The left matrix.</param>
/// <param name="Right">The right matrix.</param>
/// <param name="Product">What the tool computed.</param>
public sealed record MatrixProduct(MatrixOperand Left, MatrixOperand Right, MatrixOperand Product);