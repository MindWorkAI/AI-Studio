using System.Numerics;

namespace AIStudio.Tools.Mathematics.ExactMatrices;

/// <summary>
/// Computes with polynomials of one unknown whose coefficients are the remainders modulo a prime number.
/// </summary>
/// <remarks>
/// A polynomial is the list of its coefficients, from the exponent 0 on. The last one is never 0, and the polynomial 0 has none at all.
/// </remarks>
/// <param name="prime">The prime number, below 2^31, so that the product of two remainders fits in 64 bits.</param>
public sealed class RemainderPolynomials(long prime)
{
    private static readonly long[] X = [0, 1];

    /// <summary>
    /// The remainder of an integer, which is never negative.
    /// </summary>
    /// <param name="value">The integer.</param>
    /// <returns>The remainder.</returns>
    public long RemainderOf(BigInteger value) => (long)((value % prime + prime) % prime);

    /// <summary>
    /// The remainder of a power.
    /// </summary>
    /// <param name="value">The remainder which is raised.</param>
    /// <param name="exponent">The exponent, 0 or larger.</param>
    /// <returns>The remainder of the power.</returns>
    public long Power(long value, long exponent) => (long)BigInteger.ModPow(value, exponent, prime);

    /// <summary>
    /// A number whose square leaves a remainder, found with the algorithm of Tonelli and Shanks.
    /// </summary>
    /// <param name="value">The remainder.</param>
    /// <returns>One of the two numbers, or null when there is none, as for every second remainder.</returns>
    public long? SquareRootOf(long value)
    {
        if (value == 0)
            return 0;

        if (!this.IsSquare(value))
            return null;

        var twos = BitOperations.TrailingZeroCount(prime - 1);
        var odd = prime - 1 >> twos;
        var root = this.Power(value, (odd + 1) / 2);

        // The square of the root is the value times this error, which becomes 1 after so many squares. For a prime number whose
        // remainder modulo 4 is 3, it is 1 already:
        var error = this.Power(value, odd);
        if (error == 1)
            return root;

        var correction = this.Power(this.FindNonSquare(), odd);
        while (error != 1)
        {
            var squares = 0;
            for (var power = error; power != 1; power = power * power % prime)
                squares++;

            var factor = this.Power(correction, 1L << (twos - squares - 1));
            root = root * factor % prime;
            correction = factor * factor % prime;
            error = error * correction % prime;
            twos = squares;
        }

        return root;
    }

    private bool IsSquare(long value) => this.Power(value, (prime - 1) / 2) == 1;

    private long FindNonSquare()
    {
        var candidate = 2L;
        while (this.IsSquare(candidate))
            candidate++;

        return candidate;
    }

    /// <summary>
    /// The derivative of a polynomial.
    /// </summary>
    /// <param name="polynomial">The polynomial.</param>
    /// <returns>The derivative.</returns>
    public long[] DerivativeOf(long[] polynomial) => WithoutZeros([..polynomial.Skip(1).Select((coefficient, index) => coefficient * (index + 1) % prime)]);

    /// <summary>
    /// The polynomial with the largest degree which divides two others.
    /// </summary>
    /// <param name="first">One polynomial.</param>
    /// <param name="second">The other polynomial.</param>
    /// <returns>The common divisor, up to a factor without the unknown.</returns>
    public long[] CommonDivisorOf(long[] first, long[] second)
    {
        while (second.Length > 0)
        {
            var remainder = first.ToArray();
            this.Divide(ref remainder, second);
            (first, second) = (second, remainder);
        }

        return first;
    }

    /// <summary>
    /// Finds the degrees of the irreducible factors of a polynomial, without the factors themselves.
    /// </summary>
    /// <remarks>
    /// The product of all irreducible polynomials whose degree divides k is x^(p^k) - x for the prime number p.
    /// </remarks>
    /// <param name="polynomial">The polynomial, none of whose factors occurs twice.</param>
    /// <returns>The degrees, whose sum is that of the polynomial.</returns>
    public IReadOnlyList<int> DegreesOfFactorsOf(long[] polynomial)
    {
        var degrees = new List<int>();
        var rest = polynomial;
        var power = X;
        for (var degree = 1; 2 * degree < rest.Length; degree++)
        {
            power = this.PowerModulo(power, rest);
            var difference = power.Concat(Enumerable.Repeat(0L, Math.Max(2 - power.Length, 0))).ToArray();
            difference[1] = (difference[1] + prime - 1) % prime;
            var product = this.CommonDivisorOf(rest, WithoutZeros(difference));
            if (product.Length == 1)
                continue;

            degrees.AddRange(Enumerable.Repeat(degree, (product.Length - 1) / degree));
            var remainder = rest.ToArray();
            rest = this.Divide(ref remainder, product);
            this.Divide(ref power, rest);
        }

        if (rest.Length > 1)
            degrees.Add(rest.Length - 1);

        return degrees;
    }

    /// <summary>
    /// Raises a polynomial to the prime number, modulo another polynomial.
    /// </summary>
    private long[] PowerModulo(long[] polynomial, long[] modulus)
    {
        long[] result = [1];
        for (var bit = BitOperations.Log2((ulong)prime); bit >= 0; bit--)
        {
            result = this.MultiplyModulo(result, result, modulus);
            if ((prime >> bit & 1) == 1)
                result = this.MultiplyModulo(result, polynomial, modulus);
        }

        return result;
    }

    private long[] MultiplyModulo(long[] first, long[] second, long[] modulus)
    {
        if (first.Length == 0 || second.Length == 0)
            return [];

        var product = new long[first.Length + second.Length - 1];
        for (var index = 0; index < first.Length; index++)
            for (var other = 0; other < second.Length; other++)
                product[index + other] = (product[index + other] + first[index] * second[other]) % prime;

        this.Divide(ref product, modulus);
        return product;
    }

    /// <summary>
    /// Divides a polynomial by another one, which leaves the remainder in its place.
    /// </summary>
    private long[] Divide(ref long[] polynomial, long[] divisor)
    {
        var quotient = new long[Math.Max(polynomial.Length - divisor.Length + 1, 0)];
        var inverse = this.Power(divisor[^1], prime - 2);
        for (var exponent = quotient.Length - 1; exponent >= 0; exponent--)
        {
            var factor = polynomial[exponent + divisor.Length - 1] * inverse % prime;
            quotient[exponent] = factor;
            for (var index = 0; index < divisor.Length; index++)
                polynomial[exponent + index] = (polynomial[exponent + index] + (prime - factor) * divisor[index]) % prime;
        }

        polynomial = WithoutZeros(polynomial);
        return quotient;
    }

    private static long[] WithoutZeros(long[] coefficients) => coefficients[..(Array.FindLastIndex(coefficients, coefficient => coefficient != 0) + 1)];
}