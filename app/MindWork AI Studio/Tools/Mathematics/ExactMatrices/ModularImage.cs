namespace AIStudio.Tools.Mathematics.ExactMatrices;

/// <summary>
/// What is left of two polynomials modulo a prime number, see ModularPolynomials.
/// </summary>
/// <param name="Arithmetic">Computes modulo the prime number.</param>
/// <param name="First">The remainders of the coefficients of the first polynomial, from the exponent 0 on.</param>
/// <param name="Second">Those of the second polynomial.</param>
public sealed record ModularImage(RemainderPolynomials Arithmetic, long[] First, long[] Second);