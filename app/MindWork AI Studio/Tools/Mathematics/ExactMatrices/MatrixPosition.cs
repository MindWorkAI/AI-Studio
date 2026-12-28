namespace AIStudio.Tools.Mathematics.ExactMatrices;

/// <summary>
/// Where an entry stands in a matrix.
/// </summary>
/// <param name="Row">Its row, counted from 0.</param>
/// <param name="Column">Its column, counted from 0.</param>
public readonly record struct MatrixPosition(int Row, int Column);