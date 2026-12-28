using System.Numerics;

namespace AIStudio.Tools.Mathematics.ExactMatrices;

/// <summary>
/// What makes a number with roots an integer, such as 1 - sqrt(2) for 1 + sqrt(2), whose product is -1.
/// </summary>
/// <param name="Factor">The number to multiply by.</param>
/// <param name="Product">The integer which comes out, never 0.</param>
public sealed record ExactRationalizer(ExactPolynomial Factor, BigInteger Product);