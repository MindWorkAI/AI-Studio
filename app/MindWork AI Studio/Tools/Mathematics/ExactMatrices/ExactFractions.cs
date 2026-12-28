using System.Numerics;

namespace AIStudio.Tools.Mathematics.ExactMatrices;

/// <summary>
/// Computes with fractions of the polynomials of an ExactRing.
/// </summary>
/// <remarks>
/// It never asks whether a denominator is 0 for its value: 1 / (sin(1)^2 + cos(1)^2 - 1) is a fraction like any other here. Ask
/// ExactZeroTest before dividing.
/// </remarks>
/// <param name="ring">The ring the polynomials belong to.</param>
public sealed class ExactFractions(ExactRing ring)
{
    /// <summary>
    /// The most different roots, i included, which leave a denominator.
    /// </summary>
    /// <remarks>
    /// Each of them may double the number of terms: the inverse of a matrix with 4 rows and 16 different roots had 4.6 million
    /// characters without any roots in its denominators, and has about 7,000 with them.
    /// </remarks>
    private const int MAX_RATIONALIZED_ROOTS = 3;

    /// <summary>
    /// A fraction with a numerator and a denominator.
    /// </summary>
    /// <param name="numerator">The numerator.</param>
    /// <param name="denominator">The denominator.</param>
    /// <returns>The fraction, without a denominator when the division leaves no remainder.</returns>
    /// <exception cref="DivideByZeroException">No term is left in the denominator.</exception>
    /// <exception cref="MathComputationException">The work of the call exceeds MathLimits.MAX_MATRIX_STEPS.</exception>
    public ExactFraction Of(ExactPolynomial numerator, ExactPolynomial denominator)
    {
        if (denominator.IsZero)
            throw new DivideByZeroException();

        if (numerator.IsZero)
            return ExactFraction.ZERO;

        // The roots leave a denominator such as 1 + sqrt(2) or sqrt(2) * x, but not x + sqrt(2):
        var monomial = denominator.CommonMonomial;
        if (denominator.HasRoots && denominator.LeadingMonomial.Equals(monomial))
        {
            if (BitOperations.PopCount(denominator.Roots) > MAX_RATIONALIZED_ROOTS)
                return WithoutSameSum(numerator, denominator);

            var rationalizer = ring.RationalizerOf(denominator.WithoutFactor(BigInteger.One, monomial));
            numerator = ring.Multiply(numerator, rationalizer.Factor);
            denominator = ExactPolynomial.Of(new(0, monomial), rationalizer.Product);
        }

        if (denominator.HasUnknowns && new ExactDivisor(ring, denominator).Divide(numerator) is { } quotient)
            return ExactFraction.Of(quotient);

        return WithoutCommonFactors(numerator, denominator);
    }

    /// <summary>
    /// A fraction whose denominator keeps its roots, unless numerator and denominator are multiples of the same sum.
    /// </summary>
    /// <remarks>
    /// Such a fraction comes from multiplying a matrix with its inverse. Any other division would have to get rid of the roots first.
    /// </remarks>
    private static ExactFraction WithoutSameSum(ExactPolynomial numerator, ExactPolynomial denominator)
    {
        var numeratorContent = numerator.LeadingCoefficient.Sign < 0 ? -numerator.Content : numerator.Content;
        var denominatorContent = denominator.LeadingCoefficient.Sign < 0 ? -denominator.Content : denominator.Content;
        return numerator.WithoutFactor(numeratorContent, ExactMonomial.ONE).Equals(denominator.WithoutFactor(denominatorContent, ExactMonomial.ONE))
            ? WithoutCommonFactors(ExactPolynomial.Of(numeratorContent), ExactPolynomial.Of(denominatorContent))
            : WithoutCommonFactors(numerator, denominator);
    }

    /// <summary>
    /// Adds two fractions.
    /// </summary>
    /// <param name="first">One fraction.</param>
    /// <param name="second">The other fraction.</param>
    /// <returns>The sum.</returns>
    /// <exception cref="MathComputationException">The work of the call exceeds MathLimits.MAX_MATRIX_STEPS.</exception>
    public ExactFraction Add(ExactFraction first, ExactFraction second)
    {
        if (first.IsZero)
            return second;

        if (second.IsZero)
            return first;

        if (first.Denominator.Equals(second.Denominator))
            return this.Of(ring.Add(first.Numerator, second.Numerator), first.Denominator);

        // The integers in both denominators get their least common multiple, and the rest that of the other one when it contains it:
        var firstContent = first.Denominator.Content;
        var secondContent = second.Denominator.Content;
        var content = firstContent / BigInteger.GreatestCommonDivisor(firstContent, secondContent) * secondContent;
        var firstRest = first.Denominator.WithoutFactor(firstContent, ExactMonomial.ONE);
        var secondRest = second.Denominator.WithoutFactor(secondContent, ExactMonomial.ONE);

        ExactPolynomial rest;
        var firstFactor = ExactPolynomial.ONE;
        var secondFactor = ExactPolynomial.ONE;
        if (new ExactDivisor(ring, firstRest).Divide(secondRest) is { } missingInFirst)
        {
            rest = secondRest;
            firstFactor = missingInFirst;
        }
        else if (new ExactDivisor(ring, secondRest).Divide(firstRest) is { } missingInSecond)
        {
            rest = firstRest;
            secondFactor = missingInSecond;
        }
        else
        {
            rest = ring.Multiply(firstRest, secondRest);
            firstFactor = secondRest;
            secondFactor = firstRest;
        }

        var sum = ring.Add(
            ring.Multiply(first.Numerator, ring.Multiply(firstFactor, ExactPolynomial.Of(content / firstContent))),
            ring.Multiply(second.Numerator, ring.Multiply(secondFactor, ExactPolynomial.Of(content / secondContent))));

        return this.Of(sum, ring.Multiply(rest, ExactPolynomial.Of(content)));
    }

    /// <summary>
    /// Subtracts one fraction from another one.
    /// </summary>
    /// <param name="first">The fraction to subtract from.</param>
    /// <param name="second">The fraction which is subtracted.</param>
    /// <returns>The difference.</returns>
    /// <exception cref="MathComputationException">The work of the call exceeds MathLimits.MAX_MATRIX_STEPS.</exception>
    public ExactFraction Subtract(ExactFraction first, ExactFraction second) => this.Add(first, new(second.Numerator.Negated(), second.Denominator));

    /// <summary>
    /// Multiplies two fractions.
    /// </summary>
    /// <param name="first">One fraction.</param>
    /// <param name="second">The other fraction.</param>
    /// <returns>The product.</returns>
    /// <exception cref="MathComputationException">The work of the call exceeds MathLimits.MAX_MATRIX_STEPS.</exception>
    public ExactFraction Multiply(ExactFraction first, ExactFraction second)
    {
        if (first.IsZero || second.IsZero)
            return ExactFraction.ZERO;

        if (first.Denominator.IsOne && second.Denominator.IsOne)
            return ExactFraction.Of(ring.Multiply(first.Numerator, second.Numerator));

        // The numerator of one may cancel with the denominator of the other one:
        var left = this.Of(first.Numerator, second.Denominator);
        var right = this.Of(second.Numerator, first.Denominator);
        return WithoutCommonFactors(ring.Multiply(left.Numerator, right.Numerator), ring.Multiply(left.Denominator, right.Denominator));
    }

    /// <summary>
    /// Divides one fraction by another one.
    /// </summary>
    /// <param name="dividend">The fraction which is divided.</param>
    /// <param name="divisor">The fraction it is divided by.</param>
    /// <returns>The quotient.</returns>
    /// <exception cref="DivideByZeroException">No term is left in the numerator of the divisor.</exception>
    /// <exception cref="MathComputationException">The work of the call exceeds MathLimits.MAX_MATRIX_STEPS.</exception>
    public ExactFraction Divide(ExactFraction dividend, ExactFraction divisor) => this.Multiply(dividend, this.Of(divisor.Denominator, divisor.Numerator));

    /// <summary>
    /// Raises a fraction to a power.
    /// </summary>
    /// <param name="value">The fraction.</param>
    /// <param name="exponent">The exponent, which may be negative.</param>
    /// <returns>The power, which is 1 for the exponent 0.</returns>
    /// <exception cref="DivideByZeroException">The exponent is negative, and no term is left in the numerator.</exception>
    /// <exception cref="MathComputationException">The work of the call exceeds MathLimits.MAX_MATRIX_STEPS.</exception>
    public ExactFraction Power(ExactFraction value, int exponent)
    {
        if (exponent < 0)
            value = this.Of(value.Denominator, value.Numerator);

        var magnitude = Math.Abs(exponent);
        return WithoutCommonFactors(ring.Power(value.Numerator, magnitude), ring.Power(value.Denominator, magnitude));
    }

    /// <summary>
    /// A common multiple of the denominators of several fractions, which is the least one in most cases.
    /// </summary>
    /// <param name="values">The fractions.</param>
    /// <returns>The common multiple, which is 1 without any fractions.</returns>
    /// <exception cref="MathComputationException">The work of the call exceeds MathLimits.MAX_MATRIX_STEPS.</exception>
    public ExactPolynomial CommonDenominatorOf(IEnumerable<ExactFraction> values) => values.Select(value => value.Denominator).Distinct().Aggregate(ExactPolynomial.ONE, this.CommonMultipleOf);

    /// <summary>
    /// The numerator a fraction gets with another denominator.
    /// </summary>
    /// <param name="value">The fraction.</param>
    /// <param name="denominator">The other denominator, a multiple of that of the fraction.</param>
    /// <returns>The numerator.</returns>
    /// <exception cref="InvalidOperationException">The denominator is no multiple of that of the fraction.</exception>
    /// <exception cref="MathComputationException">The work of the call exceeds MathLimits.MAX_MATRIX_STEPS.</exception>
    public ExactPolynomial NumeratorOver(ExactFraction value, ExactPolynomial denominator)
    {
        if (value.IsZero || value.Denominator.Equals(denominator))
            return value.Numerator;

        return ring.Multiply(value.Numerator, new ExactDivisor(ring, value.Denominator).Divide(denominator) ?? throw new InvalidOperationException("The denominator is no multiple of that of the fraction."));
    }

    private ExactPolynomial CommonMultipleOf(ExactPolynomial first, ExactPolynomial second)
    {
        if (new ExactDivisor(ring, second).Divide(first) is not null)
            return first;

        if (new ExactDivisor(ring, first).Divide(second) is not null)
            return second;

        return ring.Multiply(first, second.WithoutFactor(BigInteger.GreatestCommonDivisor(first.Content, second.Content), ExactMonomial.ONE));
    }

    /// <summary>
    /// Cancels the integers and the unknowns which divide every term of both, and gives the denominator a positive sign.
    /// </summary>
    /// <param name="numerator">The numerator.</param>
    /// <param name="denominator">The denominator, other than 0.</param>
    /// <returns>The fraction.</returns>
    internal static ExactFraction WithoutCommonFactors(ExactPolynomial numerator, ExactPolynomial denominator)
    {
        if (numerator.IsZero)
            return ExactFraction.ZERO;

        var integer = BigInteger.GreatestCommonDivisor(numerator.Content, denominator.Content);
        if (denominator.LeadingCoefficient.Sign < 0)
            integer = -integer;

        var monomial = numerator.CommonMonomial.CommonDivisorWith(denominator.CommonMonomial);
        return integer.IsOne && monomial.IsOne
            ? new(numerator, denominator)
            : new(numerator.WithoutFactor(integer, monomial), denominator.WithoutFactor(integer, monomial));
    }
}