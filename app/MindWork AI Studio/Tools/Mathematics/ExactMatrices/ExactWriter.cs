using System.Globalization;
using System.Numerics;

using AngouriMath;

using PeterO.Numbers;

namespace AIStudio.Tools.Mathematics.ExactMatrices;

/// <summary>
/// Writes the values of an ExactRing as expressions, in the form in which a person would write them.
/// </summary>
/// <remarks>
/// Such a form needs no simplification anymore: 3 * sqrt(14) / 14, 1 - t, or -t / (t^2 - 1). The largest powers come first,
/// and within them, a number comes before roots and before i. A negative term does not begin a sum when a positive one can.
/// </remarks>
/// <param name="ring">The ring the values belong to.</param>
public sealed class ExactWriter(ExactRing ring)
{
    private const string PLACEHOLDER_PREFIX = "u_";

    private static readonly Entity MINUS_ONE = Entity.Number.Integer.Create(-1);

    /// <summary>
    /// Writes a polynomial.
    /// </summary>
    /// <param name="value">The polynomial.</param>
    /// <returns>The expression.</returns>
    public Entity Write(ExactPolynomial value) => this.Write(value, BigInteger.One, false);

    /// <summary>
    /// Writes a polynomial with a variable in place of each unknown, so that functions for polynomials take it.
    /// </summary>
    /// <param name="value">The polynomial.</param>
    /// <returns>The expression, whose variables are those of PlaceholderFor.</returns>
    public Entity WriteWithPlaceholders(ExactPolynomial value) => this.Write(value, BigInteger.One, true);

    /// <summary>
    /// The variable in place of an unknown.
    /// </summary>
    /// <param name="unknown">The position of the unknown in its ring.</param>
    /// <returns>The variable.</returns>
    public static Entity.Variable PlaceholderFor(int unknown) => MathS.Var(string.Create(CultureInfo.InvariantCulture, $"{PLACEHOLDER_PREFIX}{unknown}"));

    /// <summary>
    /// The unknown a variable stands for.
    /// </summary>
    /// <param name="placeholder">The variable.</param>
    /// <returns>The position of the unknown in its ring, or null when the variable is no placeholder.</returns>
    public static int? UnknownOf(Entity.Variable placeholder) =>
        placeholder.Name.StartsWith(PLACEHOLDER_PREFIX, StringComparison.Ordinal) && int.TryParse(placeholder.Name.AsSpan(PLACEHOLDER_PREFIX.Length), NumberStyles.None, CultureInfo.InvariantCulture, out var unknown)
            ? unknown
            : null;

    /// <summary>
    /// Writes a fraction.
    /// </summary>
    /// <param name="value">The fraction.</param>
    /// <returns>The expression.</returns>
    public Entity Write(ExactFraction value)
    {
        if (value.Denominator.Integer is { } divisor)
            return this.Write(value.Numerator, divisor, false);

        var isNegative = IsNegativeThroughout(value.Numerator);
        var quotient = this.Write(isNegative ? value.Numerator.Negated() : value.Numerator) / this.Write(value.Denominator);
        return isNegative ? MINUS_ONE * quotient : quotient;
    }

    /// <summary>
    /// Writes a power of an unknown. The third power of sqrt(x) becomes x^(3/2), and its second one x.
    /// </summary>
    /// <param name="unknown">The unknown.</param>
    /// <param name="exponent">The exponent, at least 1.</param>
    /// <returns>The expression.</returns>
    public static Entity Write(ExactUnknown unknown, int exponent)
    {
        if (unknown.Expression is not Entity.Powf(var powerBase, Entity.Number.Rational root))
            return exponent == 1 ? unknown.Expression : MathS.Pow(unknown.Expression, exponent);

        var whole = NumberOf(root.ERational.Numerator.ToBigInteger() * exponent, root.ERational.Denominator.ToBigInteger());
        return whole.Equals(Entity.Number.Integer.One) ? powerBase : MathS.Pow(powerBase, whole);
    }

    /// <summary>
    /// Whether the minus sign of a value can stand in front of it, since all of its terms have one.
    /// </summary>
    /// <param name="value">The value.</param>
    internal static bool IsNegativeThroughout(ExactPolynomial value) => value.Terms.Values.All(coefficient => coefficient.Sign < 0);

    private Entity Write(ExactPolynomial value, BigInteger divisor, bool withPlaceholders)
    {
        if (value.Integer is { } integer)
            return NumberOf(integer, divisor);

        var common = BigInteger.GreatestCommonDivisor(value.Content, divisor);
        value = value.WithoutFactor(common, ExactMonomial.ONE);
        divisor /= common;
        if (IsNegativeThroughout(value))
            return MINUS_ONE * this.WriteSum(value.Negated(), divisor, withPlaceholders);

        return this.WriteSum(value, divisor, withPlaceholders);
    }

    private Entity WriteSum(ExactPolynomial value, BigInteger divisor, bool withPlaceholders)
    {
        // Each term keeps its place, except that the first positive one begins:
        var terms = value.Terms
            .OrderByDescending(term => term.Key.Monomial)
            .ThenBy(term => term.Key.Roots & ExactTerm.IMAGINARY_UNIT)
            .ThenBy(term => ring.RadicandOf(term.Key.Roots))
            .ToList();
        var first = terms.FindIndex(term => term.Value.Sign > 0);
        var sum = this.WriteTerm(terms[first].Key, terms[first].Value, withPlaceholders);
        foreach (var (term, coefficient) in terms.Where((_, index) => index != first))
        {
            var written = this.WriteTerm(term, BigInteger.Abs(coefficient), withPlaceholders);
            sum = coefficient.Sign < 0 ? sum - written : sum + written;
        }

        return divisor.IsOne ? sum : sum / NumberOf(divisor, BigInteger.One);
    }

    /// <summary>
    /// Writes a term with a positive coefficient, such as 2 * sqrt(3) * x^2.
    /// </summary>
    private Entity WriteTerm(ExactTerm term, BigInteger coefficient, bool withPlaceholders)
    {
        var factors = new List<Entity>();
        if (!coefficient.IsOne || term == ExactTerm.ONE)
            factors.Add(NumberOf(coefficient, BigInteger.One));

        if ((term.Roots & ExactTerm.IMAGINARY_UNIT) != 0)
            factors.Add(MathS.i);

        var radicand = ring.RadicandOf(term.Roots);
        if (!radicand.IsOne)
            factors.Add(MathS.Sqrt(NumberOf(radicand, BigInteger.One)));

        factors.AddRange(term.Monomial.Unknowns.Select(unknown => Write(withPlaceholders ? ExactUnknown.Of(PlaceholderFor(unknown)) : ring.Unknowns[unknown], term.Monomial.ExponentOf(unknown))));
        return factors.Aggregate((product, factor) => product * factor);
    }

    /// <summary>
    /// A fraction of two integers in lowest terms.
    /// </summary>
    /// <remarks>
    /// The fraction is reduced here, since reducing it with ERational takes minutes for a large one.
    /// </remarks>
    /// <param name="numerator">The numerator.</param>
    /// <param name="denominator">The denominator, greater than 0.</param>
    /// <returns>The number.</returns>
    internal static Entity.Number.Rational NumberOf(BigInteger numerator, BigInteger denominator)
    {
        if (numerator.IsZero)
            return Entity.Number.Integer.Zero;

        var common = BigInteger.GreatestCommonDivisor(numerator, denominator);
        return denominator == common
            ? Entity.Number.Integer.Create((numerator / common).ToEInteger())
            : Entity.Number.Rational.Create(ERational.Create((numerator / common).ToEInteger(), (denominator / common).ToEInteger()));
    }
}