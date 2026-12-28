using System.Numerics;

namespace AIStudio.Tools.Mathematics.ExactMatrices;

/// <summary>
/// A polynomial as a product, such as -2 * (t + 1) * (t - 1)^2.
/// </summary>
/// <param name="Content">The integer among the factors, with the sign.</param>
/// <param name="Factors">The other factors with their exponents, none of which is a number.</param>
/// <param name="IsComplete">Whether no factor can be taken apart any further with fractions as coefficients.</param>
public sealed record ExactFactorization(BigInteger Content, IReadOnlyList<KeyValuePair<ExactPolynomial, int>> Factors, bool IsComplete);