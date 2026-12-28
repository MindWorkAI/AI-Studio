using System.Numerics;

namespace AIStudio.Tools.Mathematics.ExactMatrices;

/// <summary>
/// A quotient of two polynomials, such as sqrt(2)/3 or t/(t^2 - 1).
/// </summary>
/// <remarks>
/// ExactFractions makes and combines them. The denominator is a positive integer, or it contains unknowns or more roots than
/// anybody would want to get rid of. Integers and unknowns which divide every term of both are cancelled, but not every common
/// factor, see ExactCancellation. The same value may therefore have several forms, but only 0 has a numerator which is 0.
/// </remarks>
/// <param name="Numerator">The numerator.</param>
/// <param name="Denominator">The denominator, other than 0.</param>
public sealed record ExactFraction(ExactPolynomial Numerator, ExactPolynomial Denominator)
{
    /// <summary>
    /// The number 0.
    /// </summary>
    public static readonly ExactFraction ZERO = Of(ExactPolynomial.ZERO);

    /// <summary>
    /// The number 1.
    /// </summary>
    public static readonly ExactFraction ONE = Of(ExactPolynomial.ONE);

    /// <summary>
    /// A value without a denominator.
    /// </summary>
    /// <param name="value">The value.</param>
    /// <returns>The fraction.</returns>
    public static ExactFraction Of(ExactPolynomial value) => new(value, ExactPolynomial.ONE);

    /// <summary>
    /// An integer.
    /// </summary>
    /// <param name="value">The integer.</param>
    /// <returns>The fraction.</returns>
    public static ExactFraction Of(BigInteger value) => Of(ExactPolynomial.Of(value));

    /// <summary>
    /// Whether no term is left in the numerator.
    /// </summary>
    public bool IsZero => this.Numerator.IsZero;

    /// <summary>
    /// Whether it contains an unknown.
    /// </summary>
    public bool HasUnknowns => this.Numerator.HasUnknowns || this.Denominator.HasUnknowns;
}