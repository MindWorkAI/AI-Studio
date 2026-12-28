using AIStudio.Tools.CalculationResults;
using AIStudio.Tools.Mathematics;

namespace AIStudio.Tools.ToolCallingSystem.ToolCallingImplementations.Mathematics;

/// <summary>
/// The arguments of a call of linear_algebra, checked against the operation, but not yet read as mathematics.
/// </summary>
/// <param name="Operation">What to do.</param>
/// <param name="Vectors">The vectors in their order, which may be none next to a matrix. Their number and their lengths fit the operation.</param>
/// <param name="Coefficients">The coefficients as the model wrote them, one for each vector or for the matrix; empty for an operation without any.</param>
/// <param name="Norm">How a length or a distance is measured.</param>
public sealed record LinearAlgebraRequest(LinearAlgebraOperation Operation, IReadOnlyList<VectorArgument> Vectors, IReadOnlyList<string> Coefficients, VectorNorm Norm = VectorNorm.EUCLIDEAN)
{
    /// <summary>
    /// The matrix, whose size fits the operation; null for an operation with vectors only.
    /// </summary>
    public MatrixArgument? Matrix { get; init; }

    /// <summary>
    /// The second matrix, whose size fits the first one; null for an operation without one.
    /// </summary>
    public MatrixArgument? SecondMatrix { get; init; }

    /// <summary>
    /// The exponent of a power; 1 for any other operation.
    /// </summary>
    public int Exponent { get; init; } = 1;

    /// <summary>
    /// The matrices in their order: none, one, or two.
    /// </summary>
    public IEnumerable<MatrixArgument> Matrices => new[] { this.Matrix, this.SecondMatrix }.OfType<MatrixArgument>();

    /// <summary>
    /// The stored results which the arguments name, one which stands for several arguments each time.
    /// </summary>
    public IEnumerable<StoredCalculationResult> StoredResults => this.Matrices.Select(matrix => matrix.Stored).Concat(this.Vectors.Select(vector => vector.Stored)).OfType<StoredCalculationResult>();

    /// <summary>
    /// What the stored results pass on to the result, one for each of them, once their files were read.
    /// </summary>
    public IEnumerable<StoredResultOrigin> Origins => this.Matrices.Select(matrix => matrix.Origin).Concat(this.Vectors.Select(vector => vector.Origin)).OfType<StoredResultOrigin>().Distinct();
}