namespace AIStudio.Tools.Mathematics.ExactMatrices;

/// <summary>
/// What a division of polynomials of one unknown gives: the dividend is the divisor times the quotient, plus the remainder.
/// </summary>
/// <param name="Quotient">The quotient.</param>
/// <param name="Remainder">The remainder, whose degree is smaller than that of the divisor.</param>
public sealed record PolynomialQuotient(ExactFraction Quotient, ExactFraction Remainder);