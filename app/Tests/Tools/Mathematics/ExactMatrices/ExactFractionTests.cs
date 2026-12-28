using System.Numerics;

using AIStudio.Tools.Mathematics.ExactMatrices;

using AngouriMath;

namespace AIStudio.Tests.Tools.Mathematics.ExactMatrices;

/// <summary>
/// Checks fractions of polynomials: how they are combined, cancelled, and written.
/// </summary>
[TestFixture]
public sealed class ExactFractionTests
{
    private ExactRing ring = null!;

    private ExactFractions fractions = null!;

    private ExactWriter writer = null!;

    private ExactCancellation cancellation = null!;

    [SetUp]
    public void MakeARing()
    {
        this.ring = new(CancellationToken.None);
        this.fractions = new(this.ring);
        this.writer = new(this.ring);
        this.cancellation = new(this.ring, this.writer);
    }

    private ExactFraction T => ExactFraction.Of(this.ring.UnknownFor(MathS.Var("t")));

    private static ExactFraction Number(long value) => ExactFraction.Of(value);

    private ExactFraction Root(long radicand) => ExactFraction.Of(this.ring.SquareRootOf(radicand)!);

    private ExactFraction Quotient(ExactFraction dividend, ExactFraction divisor) => this.fractions.Divide(dividend, divisor);

    private string Text(ExactFraction value) => this.writer.Write(value).ToString();

    private string Latex(ExactFraction value) => this.writer.Write(value).Latexize();

    [Test]
    public void WritesNumbersAsAPersonWould()
    {
        var i = this.Root(-1);
        using (Assert.EnterMultipleScope())
        {
            Assert.That(this.Text(Number(0)), Is.EqualTo("0"));
            Assert.That(this.Text(this.Quotient(Number(6), Number(-4))), Is.EqualTo("-3/2"));
            Assert.That(this.Text(this.Quotient(Number(3), this.Root(14))), Is.EqualTo("3 * sqrt(14) / 14"));
            Assert.That(this.Text(this.Quotient(Number(-3), this.Root(8))), Is.EqualTo("-3 * sqrt(2) / 4"));
            Assert.That(this.Latex(this.Quotient(Number(-3), this.Root(8))), Is.EqualTo(@"-\frac{3 \cdot \sqrt{2}}{4}"));
            Assert.That(this.Text(this.fractions.Add(this.Root(8), Number(-3))), Is.EqualTo("2 * sqrt(2) - 3"));
            Assert.That(this.Text(this.fractions.Subtract(Number(3), i)), Is.EqualTo("3 - i"));
            Assert.That(this.Text(this.Quotient(this.Root(-12), Number(5))), Is.EqualTo("2 * i * sqrt(3) / 5"));
            Assert.That(this.Text(this.Quotient(Number(1), this.fractions.Add(Number(1), this.Root(2)))), Is.EqualTo("sqrt(2) - 1"));
        }
    }

    [Test]
    public void WritesFormulasAsAPersonWould()
    {
        var square = this.fractions.Power(this.T, 2);
        using (Assert.EnterMultipleScope())
        {
            Assert.That(this.Text(this.fractions.Subtract(Number(1), this.T)), Is.EqualTo("1 - t"));
            Assert.That(this.Text(this.fractions.Subtract(Number(-1), this.T)), Is.EqualTo("-(t + 1)"));
            Assert.That(this.Text(this.Quotient(this.fractions.Add(square, Number(2)), Number(6))), Is.EqualTo("(t ^ 2 + 2) / 6"));
            Assert.That(this.Text(this.Quotient(Number(-1), this.fractions.Subtract(square, Number(1)))), Is.EqualTo("-1 / (t ^ 2 - 1)"));
            Assert.That(this.Text(this.Quotient(Number(1), this.fractions.Subtract(Number(1), square))), Is.EqualTo("-1 / (t ^ 2 - 1)"), "The denominator begins with a positive term.");
            Assert.That(this.Latex(this.Quotient(this.T, this.fractions.Subtract(square, Number(1)))), Is.EqualTo(@"\frac{t}{{t}^{2}-1}"));
        }
    }

    [Test]
    public void WritesThePowersOfARootAsOnePower()
    {
        var root = ExactFraction.Of(this.ring.UnknownFor(MathS.Sqrt(MathS.Var("x"))));
        using (Assert.EnterMultipleScope())
        {
            Assert.That(this.Text(root), Is.EqualTo("sqrt(x)"));
            Assert.That(this.Text(this.fractions.Power(root, 2)), Is.EqualTo("x"));
            Assert.That(this.Text(this.fractions.Power(root, 3)), Is.EqualTo("x ^ (3/2)"));
            Assert.That(this.Text(this.fractions.Power(root, 4)), Is.EqualTo("x ^ 2"));
        }
    }

    [Test]
    public void KeepsNoRootAloneInADenominator()
    {
        var quotient = this.Quotient(Number(1), this.fractions.Multiply(this.Root(2), this.T));
        using (Assert.EnterMultipleScope())
        {
            Assert.That(this.Text(quotient), Is.EqualTo("sqrt(2) / (2 * t)"));
            Assert.That(this.Text(this.Quotient(this.Root(6), this.Root(3))), Is.EqualTo("sqrt(2)"));
            Assert.That(this.Text(this.Quotient(Number(1), this.Root(-1))), Is.EqualTo("-i"));
        }
    }

    [Test]
    public void KeepsManyRootsInADenominator()
    {
        var three = this.fractions.Add(this.Root(2), this.fractions.Add(this.Root(3), this.Root(5)));
        var four = this.fractions.Add(three, this.Root(7));
        var quotient = this.Quotient(Number(1), four);
        using (Assert.EnterMultipleScope())
        {
            Assert.That(this.Text(this.Quotient(Number(1), three)), Is.EqualTo("(3 * sqrt(2) + 2 * sqrt(3) - sqrt(30)) / 12"));
            Assert.That(this.Text(quotient), Is.EqualTo("1 / (sqrt(2) + sqrt(3) + sqrt(5) + sqrt(7))"), "Without the roots, it would have 16 terms.");
            Assert.That(this.Text(this.fractions.Multiply(quotient, four)), Is.EqualTo("1"));
            Assert.That(this.Text(this.fractions.Of(four.Numerator.WithoutFactor(BigInteger.MinusOne, ExactMonomial.ONE), this.fractions.Multiply(four, Number(3)).Numerator)), Is.EqualTo("-1/3"));
            Assert.That(this.fractions.Subtract(quotient, quotient).IsZero, Is.True);
        }
    }

    [Test]
    public void AddsFractionsWithTheSmallestDenominator()
    {
        var minus = this.fractions.Subtract(this.T, Number(1));
        var plus = this.fractions.Add(this.T, Number(1));
        var half = this.Quotient(Number(1), this.fractions.Multiply(Number(2), minus));
        var third = this.Quotient(Number(1), this.fractions.Multiply(Number(3), minus));
        using (Assert.EnterMultipleScope())
        {
            Assert.That(this.Text(this.fractions.Add(this.Quotient(Number(1), Number(6)), this.Quotient(Number(1), Number(10)))), Is.EqualTo("4/15"));
            Assert.That(this.Text(this.fractions.Add(half, third)), Is.EqualTo("5 / (6 * t - 6)"));
            Assert.That(this.Text(this.fractions.Add(this.Quotient(Number(1), minus), this.Quotient(Number(1), plus))), Is.EqualTo("2 * t / (t ^ 2 - 1)"));
            Assert.That(this.Text(this.fractions.Subtract(this.Quotient(this.T, minus), this.Quotient(Number(1), minus))), Is.EqualTo("1"));
            Assert.That(this.fractions.Subtract(half, half).IsZero, Is.True);
        }
    }

    [Test]
    public void RaisesFractionsToNegativePowers()
    {
        var value = this.Quotient(this.T, Number(3));
        using (Assert.EnterMultipleScope())
        {
            Assert.That(this.Text(this.fractions.Power(value, -2)), Is.EqualTo("9 / t ^ 2"));
            Assert.That(this.Text(this.fractions.Power(value, 0)), Is.EqualTo("1"));
            Assert.Throws<DivideByZeroException>(() => this.fractions.Power(ExactFraction.ZERO, -1));
            Assert.Throws<DivideByZeroException>(() => this.fractions.Divide(value, ExactFraction.ZERO));
        }
    }

    [Test]
    public void CancelsCommonFactors()
    {
        var minus = this.fractions.Subtract(this.T, Number(1));
        var plus = this.fractions.Add(this.T, Number(1));
        var numerator = this.fractions.Multiply(this.fractions.Power(minus, 2), this.T);
        var denominator = this.fractions.Multiply(minus, this.fractions.Multiply(plus, this.fractions.Power(this.T, 3)));
        var quotient = this.fractions.Of(numerator.Numerator, denominator.Numerator);
        using (Assert.EnterMultipleScope())
        {
            Assert.That(this.Text(this.cancellation.Cancel(quotient)), Is.EqualTo("(t - 1) / (t ^ 3 + t ^ 2)"));
            Assert.That(this.cancellation.Cancel(Number(5)), Is.EqualTo(Number(5)));
        }
    }

    [Test]
    public void TakesPolynomialsApart()
    {
        // t^3 - t^2 - t + 1 is the determinant of a matrix with t on the diagonal and 1 everywhere else, up to a factor:
        var t = this.T.Numerator;
        var cube = this.ring.Add(this.ring.Add(this.ring.Power(t, 3), this.ring.Power(t, 2).Negated()), this.ring.Add(t.Negated(), ExactPolynomial.ONE));
        var factorization = this.cancellation.FactorsOf(this.ring.Multiply(cube, ExactPolynomial.Of(new BigInteger(-6))));
        using (Assert.EnterMultipleScope())
        {
            Assert.That(factorization.Content, Is.EqualTo(new BigInteger(-6)));
            Assert.That(factorization.IsComplete, Is.True);
            Assert.That(factorization.Factors.Select(factor => $"({this.writer.Write(factor.Key)})^{factor.Value}"), Is.EquivalentTo(new[] { "(t + 1)^1", "(t - 1)^2" }));
        }
    }

    [Test]
    public void KeepsAPolynomialTheLibraryCannotTakeApart()
    {
        // The determinant of a matrix of three rows with nine variables:
        var entries = Enumerable.Range(1, 9).Select(number => this.ring.UnknownFor(MathS.Var($"a_{number}"))).ToArray();
        var determinant = ExactPolynomial.ZERO;
        foreach (var (first, second, third, isOdd) in new[] { (0, 4, 8, false), (1, 5, 6, false), (2, 3, 7, false), (2, 4, 6, true), (1, 3, 8, true), (0, 5, 7, true) })
        {
            var product = this.ring.Multiply(entries[first], this.ring.Multiply(entries[second], entries[third]));
            determinant = this.ring.Add(determinant, isOdd ? product.Negated() : product);
        }

        var common = this.ring.Add(entries[0], ExactPolynomial.ONE);
        var quotient = this.fractions.Of(common, this.ring.Multiply(common, determinant));
        using (Assert.EnterMultipleScope())
        {
            Assert.That(this.cancellation.FactorsOf(determinant).Factors.Single().Key, Is.EqualTo(determinant));
            Assert.That(quotient.Denominator.Terms, Has.Count.EqualTo(12));
            Assert.That(this.writer.Write(determinant).ToString(), Is.EqualTo("a_1 * a_5 * a_9 - a_1 * a_6 * a_8 - a_2 * a_4 * a_9 + a_2 * a_6 * a_7 + a_3 * a_4 * a_8 - a_3 * a_5 * a_7"));
        }
    }

    [Test]
    public void ConvertsIntegersOfAnySize()
    {
        foreach (var value in new[] { BigInteger.Zero, BigInteger.One, BigInteger.MinusOne, new(127), new(128), new(255), new(-128), new(-129), BigInteger.Pow(-7, 501) })
            using (Assert.EnterMultipleScope())
            {
                Assert.That(value.ToEInteger().ToString(), Is.EqualTo(value.ToString()));
                Assert.That(value.ToEInteger().ToBigInteger(), Is.EqualTo(value));
            }
    }
}