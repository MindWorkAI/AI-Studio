using System.Numerics;

using AIStudio.Tools.Mathematics;
using AIStudio.Tools.Mathematics.ExactMatrices;

using AngouriMath;

namespace AIStudio.Tests.Tools.Mathematics.ExactMatrices;

/// <summary>
/// Checks the arithmetic with integers, roots, i, and unknowns, in which every value has a single form.
/// </summary>
[TestFixture]
public sealed class ExactRingTests
{
    private ExactRing ring = new(CancellationToken.None);

    [SetUp]
    public void BeginWithoutPrimeNumbersAndUnknowns() => this.ring = new(CancellationToken.None);

    private ExactPolynomial X => this.ring.UnknownFor(MathS.Var("x"));

    private ExactPolynomial Y => this.ring.UnknownFor(MathS.Var("y"));

    private static ExactPolynomial Number(long value) => ExactPolynomial.Of(value);

    private ExactPolynomial Root(long radicand) => this.ring.SquareRootOf(radicand)!;

    private ExactPolynomial Sum(params ExactPolynomial[] terms) => terms.Aggregate(this.ring.Add);

    private ExactPolynomial Product(params ExactPolynomial[] factors) => factors.Aggregate(this.ring.Multiply);

    [Test]
    public void GivesEveryRootASingleForm()
    {
        using (Assert.EnterMultipleScope())
        {
            Assert.That(this.Root(12), Is.EqualTo(this.Product(Number(2), this.Root(3))));
            Assert.That(this.Product(this.Root(2), this.Root(3)), Is.EqualTo(this.Root(6)));
            Assert.That(this.Product(this.Root(6), this.Root(10)), Is.EqualTo(this.Product(Number(2), this.Root(15))));
            Assert.That(this.Product(this.Root(7), this.Root(7)), Is.EqualTo(Number(7)));
            Assert.That(this.Root(1), Is.EqualTo(ExactPolynomial.ONE));
            Assert.That(this.Root(0), Is.EqualTo(ExactPolynomial.ZERO));
            Assert.That(this.Root(1_000_000_000_000), Is.EqualTo(Number(1_000_000)));
            Assert.That(this.Sum(this.Root(8), this.Product(Number(-2), this.Root(2))).IsZero, Is.True);
        }
    }

    [Test]
    public void ComputesWithRootsOfNegativeNumbers()
    {
        var i = this.Root(-1);
        using (Assert.EnterMultipleScope())
        {
            Assert.That(this.Product(i, i), Is.EqualTo(Number(-1)));
            Assert.That(this.Root(-8), Is.EqualTo(this.Product(Number(2), i, this.Root(2))));

            // The principal values: i * sqrt(2) times i * sqrt(3), and not the root of 6:
            Assert.That(this.Product(this.Root(-2), this.Root(-3)), Is.EqualTo(this.Root(6).Negated()));
            Assert.That(this.ring.Power(i, 3), Is.EqualTo(i.Negated()));
        }
    }

    [Test]
    public void TakesNoRootOfANumberItCannotTakeApart()
    {
        using (Assert.EnterMultipleScope())
        {
            Assert.That(this.ring.SquareRootOf(1_000_000_000_001), Is.Null);
            Assert.That(this.ring.SquareRootOf(BigInteger.Pow(10, 30)), Is.Null);
            Assert.That(this.ring.SquareRootOf(999_999_999_989), Is.Not.Null, "The largest prime number within the limit.");
        }
    }

    [Test]
    public void HasNoBitForMoreThanSixtyThreePrimeNumbers()
    {
        long[] primes = [..Enumerable.Range(2, 400).Where(number => Enumerable.Range(2, number - 2).All(divisor => number % divisor != 0)).Take(64).Select(number => (long)number)];
        var product = ExactPolynomial.ONE;
        var expected = BigInteger.One;
        foreach (var prime in primes[..63])
        {
            product = this.Product(product, this.Root(prime));
            expected *= prime;
        }

        using (Assert.EnterMultipleScope())
        {
            Assert.That(primes, Has.Length.EqualTo(64));
            Assert.That(this.Product(product, product), Is.EqualTo(ExactPolynomial.Of(expected)), "All 63 roots at once keep their bits apart.");
            Assert.That(this.ring.SquareRootOf(primes[63]), Is.Null);
            Assert.That(this.ring.SquareRootOf(2 * primes[62]), Is.Not.Null);
        }
    }

    [Test]
    public void ComputesWithUnknowns()
    {
        var square = this.ring.Power(this.Sum(this.X, Number(1)), 2);
        var difference = this.ring.DifferenceOfProducts(this.X, this.X, this.Y, this.Y);
        using (Assert.EnterMultipleScope())
        {
            Assert.That(square, Is.EqualTo(this.Sum(this.Product(this.X, this.X), this.Product(Number(2), this.X), Number(1))));
            Assert.That(difference, Is.EqualTo(this.Product(this.Sum(this.X, this.Y), this.Sum(this.X, this.Y.Negated()))));
            Assert.That(this.Sum(square, square.Negated()).IsZero, Is.True);
            Assert.That(this.ring.Power(this.X, 0), Is.EqualTo(ExactPolynomial.ONE));
            Assert.That(this.ring.UnknownFor(MathS.Var("x")), Is.EqualTo(this.X), "The same expression is the same unknown.");
            Assert.That(difference.Unknowns, Is.EquivalentTo(new[] { 0, 1 }));
            Assert.That(difference.GetHashCode(), Is.EqualTo(this.ring.DifferenceOfProducts(this.Y, this.Y, this.X, this.X).Negated().GetHashCode()));
        }
    }

    [Test]
    public void MakesNumbersWithRootsIntegers()
    {
        ExactPolynomial[] numbers =
        [
            Number(-3),
            this.Sum(Number(1), this.Root(2)),
            this.Sum(Number(1), this.Root(2), this.Root(3), this.Root(5)),
            this.Sum(Number(2), this.Root(-1)),
            this.Sum(this.Root(-2), this.Root(6), this.Product(Number(3), this.Root(-15))),
        ];

        foreach (var number in numbers)
        {
            var rationalizer = this.ring.RationalizerOf(number);
            using (Assert.EnterMultipleScope())
            {
                Assert.That(rationalizer.Product.IsZero, Is.False);
                Assert.That(this.Product(number, rationalizer.Factor), Is.EqualTo(ExactPolynomial.Of(rationalizer.Product)));
            }
        }

        Assert.Throws<ArgumentException>(() => this.ring.RationalizerOf(ExactPolynomial.ZERO));
    }

    [Test]
    public void DividesWhatItMultiplied()
    {
        ExactPolynomial[] values =
        [
            Number(-6),
            this.Root(6),
            this.Sum(Number(1), this.Root(2)),
            this.Sum(this.Root(-1), this.Root(3)),
            this.Sum(this.X, Number(1)),
            this.Sum(this.Product(this.Root(2), this.X), this.Y, this.Root(-3)),
            this.Sum(this.Product(this.Sum(Number(1), this.Root(2)), this.X, this.Y), this.Product(this.Root(5), this.Y, this.Y), Number(7)),
        ];

        foreach (var first in values)
        {
            foreach (var second in values)
            {
                var product = this.Product(first, second);
                Assert.That(new ExactDivisor(this.ring, second).Divide(product), Is.EqualTo(first));
            }
        }
    }

    [Test]
    public void SaysWhenADivisionLeavesARemainder()
    {
        var sum = this.Sum(this.X, Number(1));
        using (Assert.EnterMultipleScope())
        {
            Assert.That(new ExactDivisor(this.ring, sum).Divide(this.X), Is.Null);
            Assert.That(new ExactDivisor(this.ring, this.Y).Divide(sum), Is.Null);
            Assert.That(new ExactDivisor(this.ring, this.X).Divide(sum), Is.Null);
            Assert.That(new ExactDivisor(this.ring, Number(2)).Divide(sum), Is.Null);
            Assert.That(new ExactDivisor(this.ring, this.Sum(Number(3), this.Root(2))).Divide(Number(1)), Is.Null, "Its norm is 7, so the quotient is no integer combination of roots.");
            Assert.That(new ExactDivisor(this.ring, sum).Divide(ExactPolynomial.ZERO), Is.EqualTo(ExactPolynomial.ZERO));
        }
    }

    [Test]
    public void KnowsWhatAllTermsHaveInCommon()
    {
        var value = this.Sum(this.Product(Number(6), this.X, this.X, this.Y), this.Product(Number(-9), this.X, this.Y, this.Y));
        var rest = value.WithoutFactor(value.Content, value.CommonMonomial);
        using (Assert.EnterMultipleScope())
        {
            Assert.That(value.Content, Is.EqualTo(new BigInteger(3)));
            Assert.That(rest, Is.EqualTo(this.Sum(this.Product(Number(2), this.X), this.Product(Number(-3), this.Y))));
            Assert.That(ExactPolynomial.ZERO.Content, Is.EqualTo(BigInteger.Zero));
        }
    }

    [Test]
    public void StopsBeforeTheTermsGetTooMany()
    {
        // The powers of a sum of ten variables have more and more terms:
        var sum = this.Sum([..Enumerable.Range(0, 10).Select(number => this.ring.UnknownFor(MathS.Var($"x_{number}")))]);
        var exception = Assert.Throws<MathComputationException>(() => this.ring.Power(sum, 20));
        Assert.That(exception!.Message, Does.StartWith("The exact result needs more than 1,000,000 steps, which is the limit of the tool."));
    }

    [Test]
    public void StopsBeforeTheNumbersTakeTooLong()
    {
        // With 5,000 digits, a product counts 138 times, so 7,300 of them are too many:
        var number = ExactPolynomial.Of(BigInteger.Pow(10, 5_000));
        var pairs = Enumerable.Repeat(KeyValuePair.Create(number, number), 7_300);
        using (Assert.EnterMultipleScope())
        {
            Assert.That(() => this.ring.SumOfProducts(pairs), Throws.TypeOf<MathComputationException>().With.Message.EndsWith("and with the length of its numbers."));
            Assert.That(new ExactRing(CancellationToken.None).SumOfProducts(pairs.Skip(100)).IsZero, Is.False);
        }
    }

    [Test]
    public void StopsWhenItIsCancelled()
    {
        using var source = new CancellationTokenSource();
        source.Cancel();
        var cancelled = new ExactRing(source.Token);
        Assert.Throws<OperationCanceledException>(() => cancelled.Multiply(Number(2), Number(3)));
    }
}