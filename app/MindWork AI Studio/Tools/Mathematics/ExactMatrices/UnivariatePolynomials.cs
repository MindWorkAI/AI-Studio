using System.Numerics;

namespace AIStudio.Tools.Mathematics.ExactMatrices;

/// <summary>
/// Divides polynomials of a single unknown, such as those of an eigenvalue, whose coefficients are any other values of the ring.
/// </summary>
/// <remarks>
/// ExactDivisor divides polynomials of all unknowns at once, and only without a remainder. Here, the coefficients may be divided, so
/// that every division has a quotient and a remainder of a smaller degree.
/// </remarks>
/// <param name="arithmetic">The arithmetic the polynomials belong to.</param>
/// <param name="unknown">The position of the unknown in the ring.</param>
public sealed class UnivariatePolynomials(ExactArithmetic arithmetic, int unknown)
{
    /// <summary>
    /// The largest exponent of the unknown.
    /// </summary>
    /// <param name="polynomial">The polynomial.</param>
    /// <returns>The exponent, which is 0 for a polynomial without the unknown.</returns>
    public int DegreeOf(ExactPolynomial polynomial) => polynomial.Terms.Keys.Select(term => term.Monomial.ExponentOf(unknown)).DefaultIfEmpty(0).Max();

    /// <summary>
    /// The integer coefficients without their common divisor, and the first of them positive.
    /// </summary>
    /// <param name="polynomial">The polynomial, other than 0.</param>
    /// <returns>The polynomial with the same roots.</returns>
    public static ExactPolynomial PrimitiveOf(ExactPolynomial polynomial) => polynomial.WithoutFactor(polynomial.LeadingCoefficient.Sign < 0 ? -polynomial.Content : polynomial.Content, ExactMonomial.ONE);

    /// <summary>
    /// Leaves out what all coefficients have in common, such as a in a * b * x^2 + a.
    /// </summary>
    /// <param name="polynomial">The polynomial, other than 0.</param>
    /// <returns>The polynomial with the same roots, wherever what it left out is not 0.</returns>
    /// <exception cref="MathComputationException">The work of the call exceeds MathLimits.MAX_MATRIX_STEPS.</exception>
    public ExactPolynomial WithoutCommonFactor(ExactPolynomial polynomial) => this.WithoutDenominators(this.FractionsOf(polynomial));

    /// <summary>
    /// The derivative by the unknown.
    /// </summary>
    /// <param name="polynomial">The polynomial.</param>
    /// <returns>The derivative.</returns>
    public ExactPolynomial DerivativeOf(ExactPolynomial polynomial) => this.Join([..polynomial.CoefficientsOf(unknown).Skip(1).Select((coefficient, index) => arithmetic.Ring.Multiply(coefficient, ExactPolynomial.Of(index + 1)))]);

    /// <summary>
    /// The matrix whose determinant is 0 exactly when two polynomials have a common root, or both a smaller degree than written.
    /// </summary>
    /// <param name="first">One polynomial.</param>
    /// <param name="second">The other polynomial. At least one of the two contains the unknown.</param>
    /// <returns>The matrix of Sylvester.</returns>
    public ExactMatrix SylvesterMatrixOf(ExactPolynomial first, ExactPolynomial second)
    {
        var firstCoefficients = first.CoefficientsOf(unknown);
        var secondCoefficients = second.CoefficientsOf(unknown);
        var firstRows = secondCoefficients.Count - 1;
        var size = firstRows + firstCoefficients.Count - 1;
        return ExactMatrix.Of(size, size, (row, column) =>
        {
            var coefficients = row < firstRows ? firstCoefficients : secondCoefficients;
            var exponent = coefficients.Count - 1 - column + (row < firstRows ? row : row - firstRows);
            return exponent >= 0 && exponent < coefficients.Count ? ExactFraction.Of(coefficients[exponent]) : ExactFraction.ZERO;
        });
    }

    /// <summary>
    /// The polynomial with the largest degree which divides two others.
    /// </summary>
    /// <param name="first">One polynomial, other than 0.</param>
    /// <param name="second">The other polynomial, other than 0.</param>
    /// <returns>The common divisor without denominators.</returns>
    /// <exception cref="MathComputationException">The work of the call exceeds MathLimits.MAX_MATRIX_STEPS, or nothing decides whether a coefficient is 0.</exception>
    public ExactPolynomial CommonDivisorOf(ExactPolynomial first, ExactPolynomial second)
    {
        var dividend = this.FractionsOf(first);
        var divisor = this.WithoutZeros(this.FractionsOf(second));
        while (divisor.Count > 0)
        {
            var (_, remainder) = this.Divide(dividend, divisor);
            dividend = divisor;
            divisor = this.WithoutZeros(remainder);
        }

        return this.WithoutDenominators(dividend);
    }

    /// <summary>
    /// Divides a polynomial by one of its divisors.
    /// </summary>
    /// <param name="polynomial">The polynomial.</param>
    /// <param name="divisor">The divisor, whose first coefficient is not 0.</param>
    /// <returns>The quotient without denominators, so it may differ from the exact one by a factor without the unknown.</returns>
    /// <exception cref="MathComputationException">The work of the call exceeds MathLimits.MAX_MATRIX_STEPS.</exception>
    public ExactPolynomial QuotientOf(ExactPolynomial polynomial, ExactPolynomial divisor) => this.WithoutDenominators(this.Divide(this.FractionsOf(polynomial), this.FractionsOf(divisor)).Key);

    /// <summary>
    /// Divides a value whose denominator does not contain the unknown.
    /// </summary>
    /// <param name="value">The value.</param>
    /// <param name="divisor">The divisor, whose first coefficient is not 0.</param>
    /// <returns>The quotient and the remainder, both of them exact.</returns>
    /// <exception cref="MathComputationException">The work of the call exceeds MathLimits.MAX_MATRIX_STEPS.</exception>
    public PolynomialQuotient Divide(ExactFraction value, ExactPolynomial divisor)
    {
        var (quotient, remainder) = this.Divide(this.FractionsOf(value.Numerator), this.FractionsOf(divisor));
        return new(this.Join(quotient, value.Denominator), this.Join(remainder, value.Denominator));
    }

    /// <summary>
    /// The quotient and the remainder of a division, each from the exponent 0 on.
    /// </summary>
    private KeyValuePair<List<ExactFraction>, List<ExactFraction>> Divide(IReadOnlyList<ExactFraction> dividend, IReadOnlyList<ExactFraction> divisor)
    {
        var fractions = arithmetic.Fractions;
        var remainder = dividend.ToList();
        var quotient = Enumerable.Repeat(ExactFraction.ZERO, Math.Max(dividend.Count - divisor.Count + 1, 0)).ToList();
        for (var exponent = quotient.Count - 1; exponent >= 0; exponent--)
        {
            var factor = arithmetic.Cancellation.Cancel(fractions.Divide(remainder[^1], divisor[^1]));
            quotient[exponent] = factor;
            for (var index = 0; index < divisor.Count - 1; index++)
                remainder[exponent + index] = arithmetic.Cancellation.Cancel(fractions.Subtract(remainder[exponent + index], fractions.Multiply(factor, divisor[index])));

            remainder.RemoveAt(remainder.Count - 1);
        }

        return KeyValuePair.Create(quotient, remainder);
    }

    private List<ExactFraction> FractionsOf(ExactPolynomial polynomial) => [..polynomial.CoefficientsOf(unknown).Select(ExactFraction.Of)];

    private List<ExactFraction> WithoutZeros(List<ExactFraction> coefficients)
    {
        while (coefficients.Count > 0 && arithmetic.ZeroTest.IsZero(coefficients[^1].Numerator))
            coefficients.RemoveAt(coefficients.Count - 1);

        return coefficients;
    }

    private ExactPolynomial WithoutDenominators(IReadOnlyList<ExactFraction> coefficients)
    {
        // The first coefficient becomes 1 before, so that no common factor of all of them is left:
        ExactFraction[] monic = [..coefficients.Select(coefficient => arithmetic.Cancellation.Cancel(arithmetic.Fractions.Divide(coefficient, coefficients[^1])))];
        var denominator = arithmetic.Fractions.CommonDenominatorOf(monic);
        return PrimitiveOf(this.Join([..monic.Select(coefficient => arithmetic.Fractions.NumeratorOver(coefficient, denominator))]));
    }

    private ExactFraction Join(IReadOnlyList<ExactFraction> coefficients, ExactPolynomial divisor)
    {
        var denominator = arithmetic.Fractions.CommonDenominatorOf(coefficients);
        return arithmetic.Fractions.Of(this.Join([..coefficients.Select(coefficient => arithmetic.Fractions.NumeratorOver(coefficient, denominator))]), arithmetic.Ring.Multiply(denominator, divisor));
    }

    private ExactPolynomial Join(IReadOnlyList<ExactPolynomial> coefficients) => coefficients
        .Select((coefficient, exponent) => exponent == 0 ? coefficient : arithmetic.Ring.Multiply(coefficient, ExactPolynomial.Of(new(0, ExactMonomial.PowerOf(unknown, exponent)), BigInteger.One)))
        .Aggregate(ExactPolynomial.ZERO, arithmetic.Ring.Add);
}