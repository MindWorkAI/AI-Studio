using System.Numerics;

using AngouriMath;

namespace AIStudio.Tools.Mathematics.ExactMatrices;

/// <summary>
/// Takes polynomials apart into factors, and cancels the common ones of a numerator and a denominator.
/// </summary>
/// <remarks>
/// All entries of an inverse have the same denominator. It is therefore taken apart once, and each numerator is divided by its
/// factors as long as the division leaves no remainder. Only when AngouriMath cannot take a denominator apart, as with most
/// polynomials of several variables, each entry asks for its greatest common divisor.<br/><br/>
/// AngouriMath gives the factors, but the ring multiplies them again, so a wrong one is never used.<br/><br/>
/// Call it inside a computation of MathComputationService.
/// </remarks>
/// <param name="ring">The ring the polynomials belong to.</param>
/// <param name="writer">Writes the polynomials for AngouriMath.</param>
public sealed class ExactCancellation(ExactRing ring, ExactWriter writer)
{
    /// <summary>
    /// The largest product of the numbers of terms of two polynomials whose greatest common divisor is looked for.
    /// </summary>
    /// <remarks>
    /// Two polynomials with 11 terms take about 2 milliseconds, but two of three variables with 90 terms take 83, and every entry
    /// of a matrix may ask.
    /// </remarks>
    private const int MAX_TERMS_FOR_COMMON_DIVISOR = 1_000;

    private readonly Dictionary<ExactPolynomial, ExactFactorization> known = [];

    /// <summary>
    /// Takes a polynomial apart.
    /// </summary>
    /// <param name="value">The polynomial, other than 0.</param>
    /// <returns>The factors.</returns>
    public ExactFactorization FactorsOf(ExactPolynomial value)
    {
        if (this.known.TryGetValue(value, out var factorization))
            return factorization;

        return this.known[value] = this.TakeApart(value);
    }

    /// <summary>
    /// Cancels the common factors of a fraction.
    /// </summary>
    /// <param name="value">The fraction.</param>
    /// <returns>The same fraction, in lowest terms as far as the factors are known.</returns>
    /// <exception cref="MathComputationException">The work of the call exceeds MathLimits.MAX_MATRIX_STEPS.</exception>
    public ExactFraction Cancel(ExactFraction value)
    {
        if (value.IsZero || !value.Denominator.HasUnknowns)
            return value;

        var factorization = this.FactorsOf(value.Denominator);
        var numerator = value.Numerator;
        var denominator = value.Denominator;
        foreach (var (factor, exponent) in factorization.Factors)
        {
            var divisor = new ExactDivisor(ring, factor);
            for (var count = 0; count < exponent && divisor.Divide(numerator) is { } quotient; count++)
            {
                numerator = quotient;
                denominator = divisor.Divide(denominator) ?? throw new InvalidOperationException("A factor does not divide its product.");
            }
        }

        if (!factorization.IsComplete && this.CommonDivisorOf(numerator, denominator) is { } common)
        {
            var divisor = new ExactDivisor(ring, common);
            if (divisor.Divide(numerator) is { } shorterNumerator && divisor.Divide(denominator) is { } shorterDenominator)
            {
                numerator = shorterNumerator;
                denominator = shorterDenominator;
            }
        }

        return ExactFractions.WithoutCommonFactors(numerator, denominator);
    }

    private ExactFactorization TakeApart(ExactPolynomial value)
    {
        var content = value.LeadingCoefficient.Sign < 0 ? -value.Content : value.Content;
        var monomial = value.CommonMonomial;
        var rest = value.WithoutFactor(content, monomial);
        var factors = monomial.Unknowns
            .Select(unknown => KeyValuePair.Create(ExactPolynomial.Of(new(0, ExactMonomial.PowerOf(unknown)), BigInteger.One), monomial.ExponentOf(unknown)))
            .ToList();

        if (rest.IsOne)
            return new(content, factors, true);

        if (!rest.HasUnknowns || rest.HasRoots || this.FactorsFromLibrary(rest) is not { } found)
        {
            factors.Add(KeyValuePair.Create(rest, 1));
            return new(content, factors, !rest.HasUnknowns);
        }

        factors.AddRange(found);
        return new(content, factors, true);
    }

    /// <summary>
    /// Asks AngouriMath for the factors of a polynomial without roots, and multiplies them again.
    /// </summary>
    /// <returns>The factors, or null when AngouriMath knows none or their product is another one.</returns>
    private List<KeyValuePair<ExactPolynomial, int>>? FactorsFromLibrary(ExactPolynomial value)
    {
        if (MathS.Polynomials.Factor(writer.WriteWithPlaceholders(value), ExactWriter.PlaceholderFor(value.Unknowns.Min())) is not { } product)
            return null;

        var factors = new List<KeyValuePair<ExactPolynomial, int>>();
        if (!this.TryCollectFactors(product, factors))
            return null;

        // An integer among the factors is left out, since the content was taken out before; only its sign may be missing:
        var whole = factors.Aggregate(ExactPolynomial.ONE, (all, factor) => ring.Multiply(all, ring.Power(factor.Key, factor.Value)));
        if (whole.Equals(value))
            return factors;

        if (!whole.Negated().Equals(value))
            return null;

        var odd = factors.FindIndex(factor => factor.Value % 2 == 1);
        if (odd < 0)
            return null;

        factors[odd] = KeyValuePair.Create(factors[odd].Key.Negated(), factors[odd].Value);
        return factors;
    }

    private bool TryCollectFactors(Entity product, List<KeyValuePair<ExactPolynomial, int>> factors)
    {
        switch (product)
        {
            case Entity.Mulf(var first, var second):
                return this.TryCollectFactors(first, factors) && this.TryCollectFactors(second, factors);

            case Entity.Number:
                return true;

            case Entity.Powf(var powerBase, Entity.Number.Integer exponent) when exponent.EInteger.CanFitInInt32():
                if (this.ReadWithPlaceholders(powerBase) is not { } repeated)
                    return false;

                factors.Add(KeyValuePair.Create(repeated, exponent.EInteger.ToInt32Checked()));
                return true;

            default:
                if (this.ReadWithPlaceholders(product) is not { } single)
                    return false;

                factors.Add(KeyValuePair.Create(single, 1));
                return true;
        }
    }

    private ExactPolynomial? CommonDivisorOf(ExactPolynomial numerator, ExactPolynomial denominator)
    {
        if (numerator.HasRoots || denominator.HasRoots || !numerator.HasUnknowns || !denominator.HasUnknowns)
            return null;

        if ((long)numerator.Terms.Count * denominator.Terms.Count > MAX_TERMS_FOR_COMMON_DIVISOR)
            return null;

        var divisor = MathS.Polynomials.Gcd(writer.WriteWithPlaceholders(numerator), writer.WriteWithPlaceholders(denominator));
        return divisor is not null && this.ReadWithPlaceholders(divisor) is { HasUnknowns: true } common ? common : null;
    }

    /// <summary>
    /// Reads a polynomial with integers which AngouriMath made out of one with placeholders.
    /// </summary>
    /// <returns>The polynomial, or null when there is anything else in it.</returns>
    private ExactPolynomial? ReadWithPlaceholders(Entity expression)
    {
        switch (expression)
        {
            case Entity.Number.Integer integer:
                return ExactPolynomial.Of(integer.EInteger.ToBigInteger());

            case Entity.Variable variable when ExactWriter.UnknownOf(variable) is { } unknown:
                return ExactPolynomial.Of(new(0, ExactMonomial.PowerOf(unknown)), BigInteger.One);

            case Entity.Sumf(var first, var second):
                return this.ReadWithPlaceholders(first) is { } augend && this.ReadWithPlaceholders(second) is { } addend ? ring.Add(augend, addend) : null;

            case Entity.Minusf(var first, var second):
                return this.ReadWithPlaceholders(first) is { } minuend && this.ReadWithPlaceholders(second) is { } subtrahend ? ring.Add(minuend, subtrahend.Negated()) : null;

            case Entity.Mulf(var first, var second):
                return this.ReadWithPlaceholders(first) is { } left && this.ReadWithPlaceholders(second) is { } right ? ring.Multiply(left, right) : null;

            case Entity.Powf(var powerBase, Entity.Number.Integer exponent) when exponent.EInteger.Sign >= 0 && exponent.EInteger.CanFitInInt32():
                return this.ReadWithPlaceholders(powerBase) is { } repeated ? ring.Power(repeated, exponent.EInteger.ToInt32Checked()) : null;

            default:
                return null;
        }
    }
}