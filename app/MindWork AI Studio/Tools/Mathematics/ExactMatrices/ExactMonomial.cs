namespace AIStudio.Tools.Mathematics.ExactMatrices;

/// <summary>
/// A product of powers of the unknowns of an ExactRing, such as x^2 * y, without a coefficient.
/// </summary>
/// <remarks>
/// The order compares the exponents of the first unknown, then those of the second one, and so on. It stays the same when
/// both sides are multiplied by the same monomial, which the division of polynomials relies on.
/// </remarks>
public sealed class ExactMonomial : IEquatable<ExactMonomial>, IComparable<ExactMonomial>
{
    /// <summary>
    /// The product of no unknowns at all.
    /// </summary>
    public static readonly ExactMonomial ONE = new([]);

    /// <summary>
    /// The exponent of each unknown, in the order of the ring, without any 0 at the end.
    /// </summary>
    private readonly int[] exponents;

    private readonly int hashCode;

    private ExactMonomial(int[] exponents)
    {
        this.exponents = exponents;
        var hash = new HashCode();
        foreach (var exponent in exponents)
            hash.Add(exponent);

        this.hashCode = hash.ToHashCode();
    }

    /// <summary>
    /// A power of a single unknown.
    /// </summary>
    /// <param name="unknown">The position of the unknown in its ring.</param>
    /// <param name="exponent">The exponent, at least 1.</param>
    /// <returns>The power.</returns>
    public static ExactMonomial PowerOf(int unknown, int exponent = 1)
    {
        var exponents = new int[unknown + 1];
        exponents[unknown] = exponent;
        return new(exponents);
    }

    /// <summary>
    /// Whether there is no unknown in it.
    /// </summary>
    public bool IsOne => this.exponents.Length == 0;

    /// <summary>
    /// The sum of the exponents of all unknowns.
    /// </summary>
    public int Degree => this.exponents.Sum();

    /// <summary>
    /// The unknowns in it, as their positions in the ring.
    /// </summary>
    public IEnumerable<int> Unknowns => Enumerable.Range(0, this.exponents.Length).Where(unknown => this.exponents[unknown] > 0);

    /// <summary>
    /// The exponent of an unknown.
    /// </summary>
    /// <param name="unknown">The position of the unknown in its ring.</param>
    /// <returns>The exponent, which is 0 for an unknown which does not occur.</returns>
    public int ExponentOf(int unknown) => unknown < this.exponents.Length ? this.exponents[unknown] : 0;

    /// <summary>
    /// Multiplies it by another one.
    /// </summary>
    /// <param name="other">The other one.</param>
    /// <returns>The product.</returns>
    /// <exception cref="OverflowException">An exponent exceeds the range of an integer.</exception>
    public ExactMonomial Times(ExactMonomial other)
    {
        if (this.IsOne)
            return other;

        if (other.IsOne)
            return this;

        var product = new int[Math.Max(this.exponents.Length, other.exponents.Length)];
        for (var unknown = 0; unknown < product.Length; unknown++)
            product[unknown] = checked(this.ExponentOf(unknown) + other.ExponentOf(unknown));

        return new(product);
    }

    /// <summary>
    /// Divides it by another one.
    /// </summary>
    /// <param name="other">The other one.</param>
    /// <returns>The quotient, or null when an unknown would get a negative exponent.</returns>
    public ExactMonomial? DividedBy(ExactMonomial other)
    {
        if (other.IsOne)
            return this;

        var quotient = new int[Math.Max(this.exponents.Length, other.exponents.Length)];
        for (var unknown = 0; unknown < quotient.Length; unknown++)
        {
            quotient[unknown] = this.ExponentOf(unknown) - other.ExponentOf(unknown);
            if (quotient[unknown] < 0)
                return null;
        }

        return OfExponents(quotient);
    }

    /// <summary>
    /// The largest monomial which divides both.
    /// </summary>
    /// <param name="other">The other one.</param>
    /// <returns>The common divisor.</returns>
    public ExactMonomial CommonDivisorWith(ExactMonomial other)
    {
        var divisor = new int[Math.Min(this.exponents.Length, other.exponents.Length)];
        for (var unknown = 0; unknown < divisor.Length; unknown++)
            divisor[unknown] = Math.Min(this.exponents[unknown], other.exponents[unknown]);

        return OfExponents(divisor);
    }

    /// <summary>
    /// Keeps only the unknowns which meet a condition.
    /// </summary>
    /// <param name="isKept">The condition, for the position of an unknown in its ring.</param>
    /// <returns>The product of the powers which are left.</returns>
    public ExactMonomial Only(Func<int, bool> isKept)
    {
        var kept = new int[this.exponents.Length];
        for (var unknown = 0; unknown < kept.Length; unknown++)
            kept[unknown] = isKept(unknown) ? this.exponents[unknown] : 0;

        return OfExponents(kept);
    }

    /// <inheritdoc />
    public int CompareTo(ExactMonomial? other)
    {
        if (other is null)
            return 1;

        for (var unknown = 0; unknown < Math.Max(this.exponents.Length, other.exponents.Length); unknown++)
        {
            var comparison = this.ExponentOf(unknown).CompareTo(other.ExponentOf(unknown));
            if (comparison != 0)
                return comparison;
        }

        return 0;
    }

    /// <inheritdoc />
    public bool Equals(ExactMonomial? other) => other is not null && this.exponents.AsSpan().SequenceEqual(other.exponents);

    /// <inheritdoc />
    public override bool Equals(object? obj) => this.Equals(obj as ExactMonomial);

    /// <inheritdoc />
    public override int GetHashCode() => this.hashCode;

    /// <summary>
    /// A monomial with these exponents, whose zeros at the end are left out, so that equal ones are equal.
    /// </summary>
    private static ExactMonomial OfExponents(int[] exponents)
    {
        var length = exponents.Length;
        while (length > 0 && exponents[length - 1] == 0)
            length--;

        return length == 0 ? ONE : new(exponents[..length]);
    }
}