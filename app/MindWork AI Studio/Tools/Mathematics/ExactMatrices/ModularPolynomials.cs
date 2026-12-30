namespace AIStudio.Tools.Mathematics.ExactMatrices;

/// <summary>
/// Answers questions about the roots and the factors of polynomials with the remainders of their coefficients modulo prime numbers.
/// </summary>
/// <remarks>
/// The remainders have at most ten digits, while the coefficients of the characteristic polynomial of a large matrix have hundreds, and
/// what is computed from them thousands. Still, two of the answers are certain:<br/><br/>
/// - Two polynomials have a common root exactly when a certain sum of products of their coefficients, the resultant, is 0. When its
///   remainder is not 0, neither is the resultant.<br/>
/// - The factors of a polynomial leave remainders as well, whose product is that of the polynomial. When these cannot have the
///   degrees two factors would need, there are no such factors.<br/><br/>
/// A variable stands for any number, so a remainder takes its place as well, the square root of 2 becomes a number whose square
/// leaves the remainder 2, and i one whose square leaves that of -1.
/// </remarks>
/// <param name="ring">The ring the polynomials belong to.</param>
/// <param name="unknown">The position of the unknown whose values the roots are.</param>
public sealed class ModularPolynomials(ExactRing ring, int unknown)
{
    /// <summary>
    /// How many prime numbers have to agree on a common root. Each of them errs about once in 100 million cases.
    /// </summary>
    private const int CONFIRMATIONS = 3;

    /// <summary>
    /// How many prime numbers look for the degrees of factors. Most polynomials without factors take two or three.
    /// </summary>
    private const int MAX_FACTORIZATIONS = 25;

    /// <summary>
    /// How many prime numbers are tried. For each prime number below a root, only every second one serves.
    /// </summary>
    private const int MAX_PRIMES = 200;

    /// <summary>
    /// The largest degree whose possible factors fit into 64 bits, which is far more than a matrix may have rows.
    /// </summary>
    private const int MAX_DEGREE = 63;

    /// <summary>
    /// The largest prime number below 2^31. Its remainder modulo 4 is 3.
    /// </summary>
    private const long LARGEST_PRIME = 2_147_483_647;

    /// <summary>
    /// Whether two polynomials have a common root.
    /// </summary>
    /// <param name="first">One polynomial, which contains the unknown.</param>
    /// <param name="second">The other polynomial, which contains it as well.</param>
    /// <returns>False, when they certainly have none; true, when they all but certainly have one; null, when a formula or too many roots keep remainders from telling.</returns>
    public bool? HaveCommonRoot(ExactPolynomial first, ExactPolynomial second)
    {
        var confirmations = 0;
        foreach (var image in this.ImagesOf(first, second))
        {
            if (image.Arithmetic.CommonDivisorOf(image.First, image.Second).Length == 1)
                return false;

            confirmations++;
            if (confirmations == CONFIRMATIONS)
                return true;
        }

        return null;
    }

    /// <summary>
    /// Whether it is certain that a polynomial is no product of two others which contain the unknown.
    /// </summary>
    /// <param name="polynomial">The polynomial, which contains the unknown.</param>
    /// <returns>True, when this is certain. False says nothing: a few polynomials have factors modulo every prime number, but none of their own.</returns>
    public bool IsCertainlyIrreducible(ExactPolynomial polynomial)
    {
        // One bit for each degree a factor may have. The factor 1 and the polynomial itself are always there:
        var possibleDegrees = ulong.MaxValue;
        foreach (var image in this.ImagesOf(polynomial, polynomial).Take(MAX_FACTORIZATIONS))
        {
            var degree = image.First.Length - 1;
            if (degree > MAX_DEGREE)
                return false;

            // A factor which occurs twice hides its degree:
            if (image.Arithmetic.CommonDivisorOf(image.First, image.Arithmetic.DerivativeOf(image.First)).Length > 1)
                continue;

            possibleDegrees &= image.Arithmetic.DegreesOfFactorsOf(image.First).Aggregate(1UL, (degrees, one) => degrees | degrees << one);
            if (possibleDegrees == (1UL | 1UL << degree))
                return true;
        }

        return false;
    }

    /// <summary>
    /// The remainders of two polynomials, for one prime number after another which leaves both of them their degrees.
    /// </summary>
    private IEnumerable<ModularImage> ImagesOf(ExactPolynomial first, ExactPolynomial second)
    {
        int[] others = [..first.Unknowns.Concat(second.Unknowns).Where(other => other != unknown).Distinct()];
        if (!ring.AreIndependent(others))
            yield break;

        // There is a root of -1 only for prime numbers whose remainder modulo 4 is 1. The others tell more about any other root, see RootsModulo:
        var roots = first.Roots | second.Roots;
        ulong[] bits = [..Enumerable.Range(0, sizeof(ulong) * 8).Select(position => 1UL << position).Where(bit => (roots & bit) != 0)];
        foreach (var prime in PrimesFrom(bits.Contains(ExactTerm.IMAGINARY_UNIT) ? LARGEST_PRIME - 2 : LARGEST_PRIME).Take(MAX_PRIMES))
        {
            var arithmetic = new RemainderPolynomials(prime);
            if (this.RootsModulo(prime, arithmetic, bits) is not { } valueOfRoot)
                continue;

            // Any numbers serve which have nothing to do with each other. Powers of the same number would not, since they make the rows
            // of a matrix full of variables multiples of each other:
            var valueOfUnknown = others.ToDictionary(other => other, other => arithmetic.Power(1_000 + other, 65_537));
            var image = new ModularImage(arithmetic, this.RemaindersOf(first, prime, arithmetic, valueOfRoot, valueOfUnknown), this.RemaindersOf(second, prime, arithmetic, valueOfRoot, valueOfUnknown));
            if (image.First[^1] != 0 && image.Second[^1] != 0)
                yield return image;
        }
    }

    /// <summary>
    /// Numbers whose squares leave the same remainders as the prime numbers below the roots, or null when one of them has none.
    /// </summary>
    private Dictionary<ulong, long>? RootsModulo(long prime, RemainderPolynomials arithmetic, IReadOnlyList<ulong> bits)
    {
        var values = new Dictionary<ulong, long>();
        for (var index = 0; index < bits.Count; index++)
        {
            var radicand = bits[index] == ExactTerm.IMAGINARY_UNIT ? prime - 1 : arithmetic.RemainderOf(ring.RadicandOf(bits[index]));
            if (arithmetic.SquareRootOf(radicand) is not { } root)
                return null;

            // Without i, it always has a root itself, but its opposite never has. So each of them gets its turn, as x^2 - sqrt(2) has
            // no factors. With i, both or none of them have one, depending on the prime number:
            values.Add(bits[index], (prime >> (index % 16 + 2) & 1) == 0 ? root : prime - root);
        }

        return values;
    }

    private long[] RemaindersOf(ExactPolynomial polynomial, long prime, RemainderPolynomials arithmetic, IReadOnlyDictionary<ulong, long> valueOfRoot, IReadOnlyDictionary<int, long> valueOfUnknown)
    {
        var remainders = new long[polynomial.Terms.Keys.Max(term => term.Monomial.ExponentOf(unknown)) + 1];
        foreach (var (term, coefficient) in polynomial.Terms)
        {
            var value = arithmetic.RemainderOf(coefficient);
            foreach (var (bit, root) in valueOfRoot)
                if ((term.Roots & bit) != 0)
                    value = value * root % prime;

            foreach (var (other, number) in valueOfUnknown)
                value = value * arithmetic.Power(number, term.Monomial.ExponentOf(other)) % prime;

            var exponent = term.Monomial.ExponentOf(unknown);
            remainders[exponent] = (remainders[exponent] + value) % prime;
        }

        return remainders;
    }

    /// <summary>
    /// Prime numbers which leave the same remainder modulo 4 as an odd number, from there down.
    /// </summary>
    private static IEnumerable<long> PrimesFrom(long start)
    {
        for (var candidate = start; candidate > 3; candidate -= 4)
            if (IsPrime(candidate))
                yield return candidate;
    }

    private static bool IsPrime(long candidate)
    {
        for (var divisor = 3L; divisor * divisor <= candidate; divisor += 2)
            if (candidate % divisor == 0)
                return false;

        return true;
    }
}