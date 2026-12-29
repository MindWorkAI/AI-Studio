using System.Globalization;
using System.Numerics;
using System.Runtime.InteropServices;

using AngouriMath;

namespace AIStudio.Tools.Mathematics.ExactMatrices;

/// <summary>
/// Computes exactly with integers, square roots, i, and unknowns.
/// </summary>
/// <remarks>
/// AngouriMath computes with whole expressions and simplifies them afterward, so a determinant with a single root already
/// takes n! terms, see AngouriMathMatrixBehaviorTests. Here, every value has one form throughout, and equal ones are found
/// equal without any simplification, see ExactPolynomial.<br/><br/>
/// The ring keeps the prime numbers below the roots and the unknowns, so polynomials belong to the ring which made them. It
/// also counts the work, see Use: make one for each call of a tool, and call it inside a computation of
/// MathComputationService.
/// </remarks>
/// <param name="token">The cancellation token of the computation.</param>
public sealed class ExactRing(CancellationToken token)
{
    /// <summary>
    /// The most prime numbers below the roots: one bit is left for i, see ExactTerm.
    /// </summary>
    private const int MAX_PRIMES = 63;

    /// <summary>
    /// The largest number below a root which is taken apart into prime numbers. That tries up to a million divisors.
    /// </summary>
    private const long MAX_RADICAND = 1_000_000_000_000;

    /// <summary>
    /// The product of the lengths of two numbers, in bits, for which multiplying them counts as one more step, as for two numbers with 425 digits.
    /// </summary>
    /// <remarks>
    /// With it, a step takes about 1.8 microseconds on a Mac, whatever is computed. Removing seven roots from a divisor leaves
    /// numbers with thousands of digits: without it, a system with that many roots ran for 11 seconds until it was refused.
    /// </remarks>
    private const long BITS_OF_LONG_PRODUCT = 2_000_000;

    private readonly List<long> primes = [];

    private readonly List<ExactUnknown> unknowns = [];

    private readonly Dictionary<Entity, int> positionOfUnknown = [];

    private long remainingSteps = MathLimits.MAX_MATRIX_STEPS;

    /// <summary>
    /// What the unknowns stand for, in the order of their positions.
    /// </summary>
    public IReadOnlyList<ExactUnknown> Unknowns => this.unknowns;

    /// <summary>
    /// Whether no polynomial of some unknowns is 0 unless all of its coefficients are.
    /// </summary>
    /// <remarks>
    /// Neither pi nor e is a root of a polynomial with integers and their roots as coefficients. Nobody knows whether the same holds
    /// for the two together.
    /// </remarks>
    /// <param name="positions">The positions of the unknowns.</param>
    /// <returns>True, when this is certain.</returns>
    public bool AreIndependent(IEnumerable<int> positions)
    {
        ExactUnknownKind[] kinds = [..positions.Select(position => this.unknowns[position].Kind)];
        return kinds.All(kind => kind is ExactUnknownKind.VARIABLE or ExactUnknownKind.TRANSCENDENTAL_NUMBER) && kinds.Count(kind => kind is ExactUnknownKind.TRANSCENDENTAL_NUMBER) <= 1;
    }

    /// <summary>
    /// The unknown which stands for an expression. The same expression always gets the same one.
    /// </summary>
    /// <param name="expression">The expression, such as x, pi, or sin(1).</param>
    /// <returns>The unknown.</returns>
    public ExactPolynomial UnknownFor(Entity expression)
    {
        if (!this.positionOfUnknown.TryGetValue(expression, out var position))
        {
            position = this.unknowns.Count;
            this.unknowns.Add(ExactUnknown.Of(expression));
            this.positionOfUnknown[expression] = position;
        }

        return ExactPolynomial.Of(new(0, ExactMonomial.PowerOf(position)), BigInteger.One);
    }

    /// <summary>
    /// The square root of an integer, such as 2 * sqrt(3) for 12 and i * sqrt(2) for -2.
    /// </summary>
    /// <param name="radicand">The integer.</param>
    /// <returns>The root, or null when the integer is too large to be taken apart, or has too many new prime numbers.</returns>
    public ExactPolynomial? SquareRootOf(BigInteger radicand)
    {
        if (radicand.IsZero)
            return ExactPolynomial.ZERO;

        if (BigInteger.Abs(radicand) > MAX_RADICAND)
            return null;

        var rest = (long)BigInteger.Abs(radicand);
        var roots = radicand.Sign < 0 ? ExactTerm.IMAGINARY_UNIT : 0;
        long factor = 1;
        for (long divisor = 2; divisor * divisor <= rest; divisor += divisor == 2 ? 1 : 2)
        {
            while (rest % (divisor * divisor) == 0)
            {
                rest /= divisor * divisor;
                factor *= divisor;
            }

            if (rest % divisor != 0)
                continue;

            rest /= divisor;
            if (this.BitOf(divisor) is not { } bit)
                return null;

            roots |= bit;
        }

        if (rest > 1)
        {
            if (this.BitOf(rest) is not { } bit)
                return null;

            roots |= bit;
        }

        return ExactPolynomial.Of(new(roots, ExactMonomial.ONE), factor);
    }

    /// <summary>
    /// The number below a root of a term, without the sign which i stands for.
    /// </summary>
    /// <param name="roots">The root of the term.</param>
    /// <returns>The number, such as 6 for the prime numbers 2 and 3.</returns>
    public BigInteger RadicandOf(ulong roots)
    {
        var product = BigInteger.One;
        for (var index = 0; index < this.primes.Count; index++)
            if ((roots & (2UL << index)) != 0)
                product *= this.primes[index];

        return product;
    }

    /// <summary>
    /// How many digits the numbers of a value have: the decimal logarithm of the sum of all coefficients without their signs, each times its root.
    /// </summary>
    /// <remarks>
    /// The sum of a product is never larger than the product of the sums, and that of a sum never larger than their sum. So the digits
    /// of a result can be estimated before anything is computed.
    /// </remarks>
    /// <param name="value">The value, other than 0.</param>
    /// <returns>The logarithm.</returns>
    public double DigitsOf(ExactPolynomial value) => SumOfPowers(value.Terms.Select(term => BigInteger.Log10(BigInteger.Abs(term.Value)) + BigInteger.Log10(this.RadicandOf(term.Key.Roots)) / 2));

    /// <summary>
    /// The decimal logarithm of a sum, from the logarithms of its terms. The terms themselves may be too large for a double.
    /// </summary>
    /// <param name="logarithms">The logarithms of the terms.</param>
    /// <returns>The logarithm of the sum, which is negative infinity without any terms.</returns>
    internal static double SumOfPowers(IEnumerable<double> logarithms)
    {
        double[] all = [..logarithms];
        if (all.Length == 0)
            return double.NegativeInfinity;

        var largest = all.Max();
        return largest + Math.Log10(all.Sum(logarithm => Math.Pow(10, logarithm - largest)));
    }

    /// <summary>
    /// Adds two values.
    /// </summary>
    /// <param name="first">One value.</param>
    /// <param name="second">The other value.</param>
    /// <returns>The sum.</returns>
    public ExactPolynomial Add(ExactPolynomial first, ExactPolynomial second)
    {
        if (first.IsZero)
            return second;

        if (second.IsZero)
            return first;

        var sum = new Dictionary<ExactTerm, BigInteger>(first.Terms);
        foreach (var (term, coefficient) in second.Terms)
            AddTo(sum, term, coefficient);

        return new(sum);
    }

    /// <summary>
    /// Multiplies two values.
    /// </summary>
    /// <param name="first">One value.</param>
    /// <param name="second">The other value.</param>
    /// <returns>The product.</returns>
    /// <exception cref="MathComputationException">The work of the call exceeds MathLimits.MAX_MATRIX_STEPS.</exception>
    public ExactPolynomial Multiply(ExactPolynomial first, ExactPolynomial second)
    {
        if (first.IsOne)
            return second;

        if (second.IsOne)
            return first;

        var product = new Dictionary<ExactTerm, BigInteger>();
        this.AddProductTo(product, first, second, false);
        return new(product);
    }

    /// <summary>
    /// Adds up the products of pairs of values, such as one entry of the product of two matrices.
    /// </summary>
    /// <param name="factors">The pairs, as many first factors as second ones.</param>
    /// <returns>The sum.</returns>
    /// <exception cref="MathComputationException">The work of the call exceeds MathLimits.MAX_MATRIX_STEPS.</exception>
    public ExactPolynomial SumOfProducts(IEnumerable<KeyValuePair<ExactPolynomial, ExactPolynomial>> factors)
    {
        var sum = new Dictionary<ExactTerm, BigInteger>();
        foreach (var (first, second) in factors)
            this.AddProductTo(sum, first, second, false);

        return new(sum);
    }

    /// <summary>
    /// The difference of two products, first * second - third * fourth, which one step of an elimination needs.
    /// </summary>
    /// <param name="first">The first factor of the product which is subtracted from.</param>
    /// <param name="second">Its second factor.</param>
    /// <param name="third">The first factor of the product which is subtracted.</param>
    /// <param name="fourth">Its second factor.</param>
    /// <returns>The difference.</returns>
    /// <exception cref="MathComputationException">The work of the call exceeds MathLimits.MAX_MATRIX_STEPS.</exception>
    public ExactPolynomial DifferenceOfProducts(ExactPolynomial first, ExactPolynomial second, ExactPolynomial third, ExactPolynomial fourth)
    {
        var difference = new Dictionary<ExactTerm, BigInteger>();
        this.AddProductTo(difference, first, second, false);
        this.AddProductTo(difference, third, fourth, true);
        return new(difference);
    }

    /// <summary>
    /// Raises a value to a power.
    /// </summary>
    /// <param name="value">The value.</param>
    /// <param name="exponent">The exponent, at least 0.</param>
    /// <returns>The power, which is 1 for the exponent 0.</returns>
    /// <exception cref="MathComputationException">The work of the call exceeds MathLimits.MAX_MATRIX_STEPS.</exception>
    public ExactPolynomial Power(ExactPolynomial value, int exponent)
    {
        var power = ExactPolynomial.ONE;
        while (exponent > 0)
        {
            if ((exponent & 1) == 1)
                power = this.Multiply(power, value);

            exponent >>= 1;
            if (exponent > 0)
                value = this.Multiply(value, value);
        }

        return power;
    }

    /// <summary>
    /// What makes a number with roots an integer.
    /// </summary>
    /// <remarks>
    /// Changing the sign of one root in a number gives its conjugate, and the product of both does without that root. So
    /// one root after the other disappears.
    /// </remarks>
    /// <param name="number">The number, without unknowns and other than 0.</param>
    /// <returns>The factor and the integer.</returns>
    /// <exception cref="MathComputationException">The work of the call exceeds MathLimits.MAX_MATRIX_STEPS.</exception>
    public ExactRationalizer RationalizerOf(ExactPolynomial number)
    {
        var factor = ExactPolynomial.ONE;
        while (number.HasRoots)
        {
            var roots = number.Terms.Keys.First(term => term.Roots != 0).Roots;
            var root = roots & (~roots + 1);
            var conjugate = new ExactPolynomial(number.Terms.ToDictionary(term => term.Key, term => (term.Key.Roots & root) == 0 ? term.Value : -term.Value));
            factor = this.Multiply(factor, conjugate);
            number = this.Multiply(number, conjugate);
        }

        return number.Integer is { IsZero: false } product
            ? new(factor, product)
            : throw new ArgumentException("Only a number other than 0 without unknowns can be rationalized.", nameof(number));
    }

    /// <summary>
    /// Counts work against the limit of the call.
    /// </summary>
    /// <param name="steps">How many products of two terms are computed next. One of long numbers counts several times, see BITS_OF_LONG_PRODUCT.</param>
    /// <exception cref="MathComputationException">The work of the call exceeds MathLimits.MAX_MATRIX_STEPS.</exception>
    public void Use(long steps)
    {
        token.ThrowIfCancellationRequested();
        this.remainingSteps -= steps;
        if (this.remainingSteps < 0)
            throw new MathComputationException(string.Create(CultureInfo.InvariantCulture, $"The exact result needs more than {MathLimits.MAX_MATRIX_STEPS:N0} steps, which is the limit of the tool. Their number grows with the size of the matrix or the system, with the number of different variables and roots in it, and with the length of its numbers."));
    }

    /// <summary>
    /// Adds the product of two values to a sum, or subtracts it.
    /// </summary>
    /// <param name="sum">The terms of the sum.</param>
    /// <param name="first">One value.</param>
    /// <param name="second">The other value.</param>
    /// <param name="isSubtracted">Whether the product is subtracted.</param>
    /// <exception cref="MathComputationException">The work of the call exceeds MathLimits.MAX_MATRIX_STEPS.</exception>
    internal void AddProductTo(IDictionary<ExactTerm, BigInteger> sum, ExactPolynomial first, ExactPolynomial second, bool isSubtracted)
    {
        this.Use((long)first.Terms.Count * second.Terms.Count * (1 + LongestCoefficientOf(first) * LongestCoefficientOf(second) / BITS_OF_LONG_PRODUCT));
        foreach (var (firstTerm, firstCoefficient) in first.Terms)
        {
            foreach (var (secondTerm, secondCoefficient) in second.Terms)
            {
                // A root which occurs in both leaves the number below it, and i leaves -1:
                var coefficient = firstCoefficient * secondCoefficient;
                var common = firstTerm.Roots & secondTerm.Roots;
                if (common != 0)
                    coefficient *= this.RadicandOf(common);

                var isNegative = isSubtracted ^ ((common & ExactTerm.IMAGINARY_UNIT) != 0);
                AddTo(sum, new(firstTerm.Roots ^ secondTerm.Roots, firstTerm.Monomial.Times(secondTerm.Monomial)), isNegative ? -coefficient : coefficient);
            }
        }
    }

    private static long LongestCoefficientOf(ExactPolynomial value) => value.Terms.Values.Select(coefficient => coefficient.GetBitLength()).DefaultIfEmpty(0).Max();

    private static void AddTo(IDictionary<ExactTerm, BigInteger> sum, ExactTerm term, BigInteger coefficient)
    {
        if (sum is Dictionary<ExactTerm, BigInteger> dictionary)
        {
            ref var value = ref CollectionsMarshal.GetValueRefOrAddDefault(dictionary, term, out _);
            value += coefficient;
            if (value.IsZero)
                dictionary.Remove(term);

            return;
        }

        var total = sum.TryGetValue(term, out var previous) ? previous + coefficient : coefficient;
        if (total.IsZero)
            sum.Remove(term);
        else
            sum[term] = total;
    }

    /// <summary>
    /// The bit of a prime number among the roots, or null when there is none left for a new one.
    /// </summary>
    private ulong? BitOf(long prime)
    {
        var index = this.primes.IndexOf(prime);
        if (index < 0)
        {
            if (this.primes.Count == MAX_PRIMES)
                return null;

            index = this.primes.Count;
            this.primes.Add(prime);
        }

        return 2UL << index;
    }
}