using System.Numerics;

namespace AIStudio.Tools.Mathematics.ExactMatrices;

/// <summary>
/// A sum of integers, each of which may be multiplied by a square root and by unknowns, such as 3 + 2 * sqrt(6) * x.
/// </summary>
/// <remarks>
/// The square roots of different products of prime numbers are linearly independent over the rational numbers, together with i
/// as well. A value therefore has exactly one form: it is 0 exactly when no term is left. An unknown counts as independent of
/// everything else, which holds for a variable. For another one, such as pi or sin(1), ExactZeroTest decides.<br/><br/>
/// It never changes. ExactRing computes with it.
/// </remarks>
public sealed class ExactPolynomial : IEquatable<ExactPolynomial>
{
    /// <summary>
    /// The number 0.
    /// </summary>
    public static readonly ExactPolynomial ZERO = new([]);

    /// <summary>
    /// The number 1.
    /// </summary>
    public static readonly ExactPolynomial ONE = Of(BigInteger.One);

    private readonly Dictionary<ExactTerm, BigInteger> terms;

    /// <summary>
    /// Takes over the terms of a sum.
    /// </summary>
    /// <param name="terms">The coefficient of each term, none of which is 0. Nobody may change them afterward.</param>
    internal ExactPolynomial(Dictionary<ExactTerm, BigInteger> terms) => this.terms = terms;

    /// <summary>
    /// An integer.
    /// </summary>
    /// <param name="value">The integer.</param>
    /// <returns>The polynomial.</returns>
    public static ExactPolynomial Of(BigInteger value) => Of(ExactTerm.ONE, value);

    /// <summary>
    /// A single term.
    /// </summary>
    /// <param name="term">The root and the unknowns.</param>
    /// <param name="coefficient">The integer they are multiplied by.</param>
    /// <returns>The polynomial.</returns>
    public static ExactPolynomial Of(ExactTerm term, BigInteger coefficient) => new(coefficient.IsZero ? [] : new() { [term] = coefficient });

    /// <summary>
    /// The terms with their coefficients, in no particular order.
    /// </summary>
    public IReadOnlyDictionary<ExactTerm, BigInteger> Terms => this.terms;

    /// <summary>
    /// Whether no term is left.
    /// </summary>
    public bool IsZero => this.terms.Count == 0;

    /// <summary>
    /// Whether it is the number 1.
    /// </summary>
    public bool IsOne => this.Integer is { IsOne: true };

    /// <summary>
    /// Whether it contains an unknown.
    /// </summary>
    public bool HasUnknowns => this.terms.Keys.Any(term => !term.Monomial.IsOne);

    /// <summary>
    /// Whether it contains a root or i.
    /// </summary>
    public bool HasRoots => this.Roots != 0;

    /// <summary>
    /// The prime numbers below its roots, and i, one bit for each, see ExactTerm.
    /// </summary>
    public ulong Roots => this.terms.Keys.Aggregate(0UL, (all, term) => all | term.Roots);

    /// <summary>
    /// Its value when it is an integer; otherwise null.
    /// </summary>
    public BigInteger? Integer => this.terms.Count switch
    {
        0 => BigInteger.Zero,
        1 when this.terms.TryGetValue(ExactTerm.ONE, out var value) => value,
        _ => null,
    };

    /// <summary>
    /// The unknowns which occur in it, as their positions in the ring.
    /// </summary>
    public IReadOnlySet<int> Unknowns => this.terms.Keys.SelectMany(term => term.Monomial.Unknowns).ToHashSet();

    /// <summary>
    /// The largest monomial among its terms.
    /// </summary>
    /// <exception cref="InvalidOperationException">It is 0.</exception>
    public ExactMonomial LeadingMonomial => this.terms.Keys.Select(term => term.Monomial).Max() ?? throw new InvalidOperationException("The number 0 has no terms.");

    /// <summary>
    /// The coefficient of the largest monomial, next to the smallest root when it has several.
    /// </summary>
    /// <exception cref="InvalidOperationException">It is 0.</exception>
    public BigInteger LeadingCoefficient
    {
        get
        {
            var monomial = this.LeadingMonomial;
            return this.terms.Where(term => term.Key.Monomial.Equals(monomial)).MinBy(term => term.Key.Roots).Value;
        }
    }

    /// <summary>
    /// The greatest common divisor of its coefficients, which is 0 for the number 0.
    /// </summary>
    public BigInteger Content => this.terms.Values.Aggregate(BigInteger.Zero, BigInteger.GreatestCommonDivisor);

    /// <summary>
    /// How many digits its coefficients have together, about.
    /// </summary>
    public double Digits => this.terms.Values.Sum(coefficient => BigInteger.Log10(BigInteger.Abs(coefficient)) + 1);

    /// <summary>
    /// The largest monomial which divides all of its terms.
    /// </summary>
    public ExactMonomial CommonMonomial => this.IsZero ? ExactMonomial.ONE : this.terms.Keys.Select(term => term.Monomial).Aggregate((all, one) => all.CommonDivisorWith(one));

    /// <summary>
    /// Sorts it by the powers of one unknown.
    /// </summary>
    /// <param name="unknown">The position of the unknown in its ring.</param>
    /// <returns>What each power is multiplied by, from the exponent 0 on. The last one is not 0, and the number 0 has none at all.</returns>
    public IReadOnlyList<ExactPolynomial> CoefficientsOf(int unknown)
    {
        var coefficients = new List<Dictionary<ExactTerm, BigInteger>>();
        foreach (var (term, coefficient) in this.terms)
        {
            var exponent = term.Monomial.ExponentOf(unknown);
            while (coefficients.Count <= exponent)
                coefficients.Add([]);

            coefficients[exponent].Add(term with { Monomial = term.Monomial.Only(other => other != unknown) }, coefficient);
        }

        return [..coefficients.Select(coefficient => new ExactPolynomial(coefficient))];
    }

    /// <summary>
    /// Sorts it by the products of some of its unknowns.
    /// </summary>
    /// <param name="isKept">Whether an unknown is one of them. All others belong to the coefficients.</param>
    /// <returns>What each product is multiplied by. None of the coefficients is 0, and the number 0 has none at all.</returns>
    public IReadOnlyDictionary<ExactMonomial, ExactPolynomial> CoefficientsBy(Func<int, bool> isKept) => this.terms
        .GroupBy(term => term.Key.Monomial.Only(isKept))
        .ToDictionary(group => group.Key, group => new ExactPolynomial(group.ToDictionary(term => term.Key with { Monomial = term.Key.Monomial.Only(unknown => !isKept(unknown)) }, term => term.Value)));

    /// <summary>
    /// The same value with the opposite sign.
    /// </summary>
    /// <returns>The opposite.</returns>
    public ExactPolynomial Negated() => new(this.terms.ToDictionary(term => term.Key, term => -term.Value));

    /// <summary>
    /// Divides every coefficient by an integer which divides all of them, and every term by a monomial which divides all of them.
    /// </summary>
    /// <param name="divisor">The integer, such as a divisor of Content.</param>
    /// <param name="monomial">The monomial, such as a divisor of CommonMonomial.</param>
    /// <returns>The quotient.</returns>
    /// <exception cref="InvalidOperationException">The monomial does not divide every term.</exception>
    public ExactPolynomial WithoutFactor(BigInteger divisor, ExactMonomial monomial) => new(this.terms.ToDictionary(
        term => term.Key with { Monomial = term.Key.Monomial.DividedBy(monomial) ?? throw new InvalidOperationException("The monomial does not divide every term.") },
        term => term.Value / divisor));

    /// <inheritdoc />
    public bool Equals(ExactPolynomial? other) => other is not null
        && this.terms.Count == other.terms.Count
        && this.terms.All(term => other.terms.TryGetValue(term.Key, out var coefficient) && coefficient == term.Value);

    /// <inheritdoc />
    public override bool Equals(object? obj) => this.Equals(obj as ExactPolynomial);

    /// <inheritdoc />
    /// <remarks>
    /// The order of the terms means nothing, so their hash codes are added up.
    /// </remarks>
    public override int GetHashCode() => this.terms.Aggregate(0, (sum, term) => unchecked(sum + HashCode.Combine(term.Key, term.Value)));
}