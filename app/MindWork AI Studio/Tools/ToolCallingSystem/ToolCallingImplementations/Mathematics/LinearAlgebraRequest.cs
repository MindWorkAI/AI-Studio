using AIStudio.Tools.Mathematics;

namespace AIStudio.Tools.ToolCallingSystem.ToolCallingImplementations.Mathematics;

/// <summary>
/// The arguments of a call of linear_algebra, checked against the operation, but not yet read as mathematics.
/// </summary>
/// <param name="Operation">What to do.</param>
/// <param name="Vectors">The vectors, each with its entries as the model wrote them. Their number and their lengths fit the operation.</param>
/// <param name="Coefficients">The coefficients as the model wrote them, one for each vector; empty for an operation without any.</param>
/// <param name="Norm">How a length or a distance is measured.</param>
public sealed record LinearAlgebraRequest(LinearAlgebraOperation Operation, IReadOnlyList<IReadOnlyList<string>> Vectors, IReadOnlyList<string> Coefficients, VectorNorm Norm = VectorNorm.EUCLIDEAN);