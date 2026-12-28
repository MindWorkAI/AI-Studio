namespace AIStudio.Tools.Mathematics.ExactMatrices;

/// <summary>
/// Puts a value in the place of an unknown.
/// </summary>
/// <param name="arithmetic">The arithmetic the unknown belongs to.</param>
/// <param name="unknown">The position of the unknown in the ring.</param>
/// <param name="value">The value, which does not contain the unknown.</param>
public sealed class ExactSubstitution(ExactArithmetic arithmetic, int unknown, ExactFraction value)
{
    /// <summary>
    /// Replaces the unknown in a polynomial.
    /// </summary>
    /// <param name="polynomial">The polynomial.</param>
    /// <returns>Its value.</returns>
    /// <exception cref="MathComputationException">The work of the call exceeds MathLimits.MAX_MATRIX_STEPS.</exception>
    public ExactFraction Into(ExactPolynomial polynomial)
    {
        if (!polynomial.Unknowns.Contains(unknown))
            return ExactFraction.Of(polynomial);

        var fractions = arithmetic.Fractions;
        return arithmetic.Cancellation.Cancel(polynomial.CoefficientsOf(unknown).Reverse().Aggregate(ExactFraction.ZERO, (sum, coefficient) => fractions.Add(fractions.Multiply(sum, value), ExactFraction.Of(coefficient))));
    }

    /// <summary>
    /// Replaces the unknown in a fraction.
    /// </summary>
    /// <param name="fraction">The fraction, whose denominator does not contain the unknown.</param>
    /// <returns>Its value.</returns>
    /// <exception cref="MathComputationException">The work of the call exceeds MathLimits.MAX_MATRIX_STEPS.</exception>
    public ExactFraction Into(ExactFraction fraction) => fraction.Numerator.Unknowns.Contains(unknown)
        ? arithmetic.Cancellation.Cancel(arithmetic.Fractions.Divide(this.Into(fraction.Numerator), ExactFraction.Of(fraction.Denominator)))
        : fraction;
}