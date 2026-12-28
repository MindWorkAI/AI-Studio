using System.Numerics;

namespace AIStudio.Tools.Mathematics.ExactMatrices;

/// <summary>
/// Divides several polynomials by the same one, without a remainder.
/// </summary>
/// <remarks>
/// The roots in the leading coefficient of the divisor would make every step a fraction. Both sides are therefore multiplied
/// by the same number first, which turns that coefficient into an integer.
/// </remarks>
public sealed class ExactDivisor
{
    /// <summary>
    /// Puts the largest term first, so that a division always finds the next one at the beginning.
    /// </summary>
    private static readonly Comparer<ExactTerm> LARGEST_FIRST = Comparer<ExactTerm>.Create((first, second) => second.Monomial.CompareTo(first.Monomial) is var comparison and not 0 ? comparison : second.Roots.CompareTo(first.Roots));

    private readonly ExactRing ring;

    private readonly ExactMonomial leadingMonomial;

    private readonly ExactRationalizer rationalizer;

    /// <summary>
    /// The divisor, whose leading coefficient is the integer of the rationalizer.
    /// </summary>
    private readonly ExactPolynomial divisor;

    private readonly bool isOne;

    /// <summary>
    /// Prepares a division.
    /// </summary>
    /// <param name="ring">The ring both sides belong to.</param>
    /// <param name="divisor">The divisor, other than 0.</param>
    /// <exception cref="MathComputationException">The work of the call exceeds MathLimits.MAX_MATRIX_STEPS.</exception>
    public ExactDivisor(ExactRing ring, ExactPolynomial divisor)
    {
        this.ring = ring;
        this.isOne = divisor.IsOne;
        this.leadingMonomial = divisor.LeadingMonomial;
        this.rationalizer = ring.RationalizerOf(new(divisor.Terms.Where(term => term.Key.Monomial.Equals(this.leadingMonomial)).ToDictionary(term => term.Key with { Monomial = ExactMonomial.ONE }, term => term.Value)));
        this.divisor = ring.Multiply(divisor, this.rationalizer.Factor);
    }

    /// <summary>
    /// Divides a polynomial.
    /// </summary>
    /// <param name="dividend">The polynomial.</param>
    /// <returns>The quotient, or null when the division leaves a remainder.</returns>
    /// <exception cref="MathComputationException">The work of the call exceeds MathLimits.MAX_MATRIX_STEPS.</exception>
    public ExactPolynomial? Divide(ExactPolynomial dividend)
    {
        if (this.isOne || dividend.IsZero)
            return dividend;

        var quotient = new Dictionary<ExactTerm, BigInteger>();
        var multiplied = this.ring.Multiply(dividend, this.rationalizer.Factor);

        // A number divides term by term:
        if (this.divisor.Integer is not null)
        {
            foreach (var (term, coefficient) in multiplied.Terms)
            {
                var (result, rest) = BigInteger.DivRem(coefficient, this.rationalizer.Product);
                if (!rest.IsZero)
                    return null;

                quotient[term] = result;
            }

            return new(quotient);
        }

        var remainder = new SortedDictionary<ExactTerm, BigInteger>(LARGEST_FIRST);
        foreach (var (term, coefficient) in multiplied.Terms)
            remainder[term] = coefficient;

        while (remainder.Count > 0)
        {
            var (term, coefficient) = remainder.First();
            if (term.Monomial.DividedBy(this.leadingMonomial) is not { } monomial)
                return null;

            var (result, rest) = BigInteger.DivRem(coefficient, this.rationalizer.Product);
            if (!rest.IsZero)
                return null;

            var part = term with { Monomial = monomial };
            quotient[part] = result;
            this.ring.AddProductTo(remainder, ExactPolynomial.Of(part, result), this.divisor, true);
        }

        return new(quotient);
    }
}