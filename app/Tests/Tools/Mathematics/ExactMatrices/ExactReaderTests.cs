using AIStudio.Tools.Mathematics;
using AIStudio.Tools.Mathematics.ExactMatrices;

using AngouriMath.Core;

using Microsoft.Extensions.Logging.Abstractions;

namespace AIStudio.Tests.Tools.Mathematics.ExactMatrices;

/// <summary>
/// Checks how the entries of a matrix are read for exact arithmetic, and when a value counts as 0.
/// </summary>
[TestFixture]
public sealed class ExactReaderTests
{
    private static readonly MathComputationService SERVICE = new(NullLogger<MathComputationService>.Instance);

    private ExactRing ring = null!;

    private ExactFractions fractions = null!;

    private ExactWriter writer = null!;

    private ExactZeroTest zeroTest = null!;

    private DoubtfulValues doubtfulValues = null!;

    private ExactReader reader = null!;

    [SetUp]
    public void MakeAReader()
    {
        this.ring = new(CancellationToken.None);
        this.fractions = new(this.ring);
        this.writer = new(this.ring);
        this.doubtfulValues = new();
        this.zeroTest = new(this.ring, this.writer, Domain.Real, this.doubtfulValues, NullLogger.Instance);
        this.reader = new(this.ring, this.fractions, this.writer, this.zeroTest, this.doubtfulValues);
    }

    private async Task<string> ReadAndWrite(string expression) => await SERVICE.ComputeAsync(_ => this.writer.Write(this.reader.Read(EntryReader.Read(expression, "matrix"))).ToString());

    private async Task<bool> IsZero(string expression) => await SERVICE.ComputeAsync(_ => this.zeroTest.IsZero(this.reader.Read(EntryReader.Read(expression, "matrix")).Numerator));

    [TestCase("2^(3/2)", "2 * sqrt(2)")]
    [TestCase("sqrt(12)", "2 * sqrt(3)")]
    [TestCase("sqrt(2)*sqrt(3) - sqrt(6)", "0")]
    [TestCase("sqrt(2/3)", "sqrt(6) / 3")]
    [TestCase("sqrt(-2)", "i * sqrt(2)")]
    [TestCase("(1 + i)^4", "-4")]
    [TestCase("1/(1 + sqrt(2))", "sqrt(2) - 1")]
    [TestCase("(1/2)^(-3)", "8")]
    [TestCase("0.1 + 0.2", "3/10")]
    [TestCase("4^(1/6)", "2 ^ (1/3)")]
    [TestCase("(2^(1/3))^3", "2")]
    [TestCase("27^(2/3)", "9")]
    [TestCase("(-8)^(1/3)", "-2")]
    [TestCase("sqrt(3 + 2*sqrt(2))^2", "3 + 2 * sqrt(2)")]
    [TestCase("sqrt(sqrt(2))^4", "2")]
    [TestCase("sqrt(sqrt(8)/3)", "72 ^ (1/4) / 3")]
    [TestCase("sqrt(-sqrt(2))", "sqrt(-sqrt(2))")]
    [TestCase("0^2", "0")]
    public async Task ReadsRoots(string expression, string expected) => Assert.That(await this.ReadAndWrite(expression), Is.EqualTo(expected));

    [TestCase("cos(pi/3)", "1/2")]
    [TestCase("sin(-pi/4)", "-sqrt(2) / 2")]
    [TestCase("cos(pi/12)", "(sqrt(2) + sqrt(6)) / 4")]
    [TestCase("cos(5*pi/12)", "(sqrt(6) - sqrt(2)) / 4")]
    [TestCase("sin(5*pi/12)", "(sqrt(2) + sqrt(6)) / 4")]
    [TestCase("tan(5*pi/12)", "2 + sqrt(3)")]
    [TestCase("cos(17*pi/12)", "(sqrt(2) - sqrt(6)) / 4")]
    [TestCase("sin(-7*pi/12)", "-(sqrt(2) + sqrt(6)) / 4")]
    [TestCase("sin(3*pi/8)", "sqrt(2 + sqrt(2)) / 2")]
    [TestCase("tan(pi/3)", "sqrt(3)")]
    [TestCase("e^(i*pi)", "-1")]
    [TestCase("e^(i*pi/4)", "(sqrt(2) + i * sqrt(2)) / 2")]
    [TestCase("exp(-2*pi*i/3)", "-(1 + i * sqrt(3)) / 2")]
    [TestCase("e^(17*pi*i/2)", "i")]
    [TestCase("ln(1)", "0")]
    [TestCase("log(2, 8)", "3")]
    [TestCase("e^(ln(2))", "2")]
    [TestCase("abs(1 - sqrt(2))", "sqrt(2) - 1")]
    public async Task ReadsNumbersWithASimplerValue(string expression, string expected) => Assert.That(await this.ReadAndWrite(expression), Is.EqualTo(expected));

    [TestCase("pi + 1", "pi + 1")]
    [TestCase("cos(pi/7)", "cos(pi / 7)")]
    [TestCase("e^(i*pi/7)", "e ^ (i * pi / 7)")]
    [TestCase("sin(1)^2 - sin(1)*sin(1)", "0")]
    [TestCase("sin(1/10^20)", "sin(1 / 10 ^ 20)")]
    [TestCase("2 + sin(1/10^20)", "sin(1 / 10 ^ 20) + 2")]
    [TestCase("cos(pi/10^20)", "cos(pi / 10 ^ 20)")]
    public async Task KeepsNumbersWithoutASimplerValue(string expression, string expected) => Assert.That(await this.ReadAndWrite(expression), Is.EqualTo(expected));

    [TestCase("(t^2 - 1)/(t - 1)", "t + 1")]
    [TestCase("sqrt(4*x)", "2 * sqrt(x)")]
    [TestCase("x^(3/2)/sqrt(x)", "x")]
    [TestCase("1/t + 1/(2*t)", "3 / (2 * t)")]
    [TestCase("(a + b)^2 - a^2 - 2*a*b - b^2", "0")]
    [TestCase("sin(t)/2 + sin(t)/3", "5 * sin(t) / 6")]
    [TestCase("2^t*2", "2 * 2 ^ t")]
    public async Task ReadsFormulas(string expression, string expected) => Assert.That(await this.ReadAndWrite(expression), Is.EqualTo(expected));

    [Test]
    public async Task ReadsAFourierMatrixWithoutManyDigits()
    {
        for (var row = 0; row < 8; row++)
            for (var column = 0; column < 8; column++)
                Assert.That(await this.ReadAndWrite($"e^(-2*pi*i*{row * column}/8)"), Does.Not.Contain("e"));

        for (var count = 0; count < MathLimits.MAX_DOUBTFUL_VALUES; count++)
            Assert.That(() => this.doubtfulValues.Count(), Throws.Nothing);
    }

    [Test]
    public async Task KeepsWhatItCannotConfirmAnymore()
    {
        for (var count = 0; count < MathLimits.MAX_DOUBTFUL_VALUES; count++)
            this.doubtfulValues.Count();

        using (Assert.EnterMultipleScope())
        {
            Assert.That(await this.ReadAndWrite("e^(ln(2))"), Is.EqualTo("e ^ ln(2)"));
            Assert.That(await this.ReadAndWrite("cos(pi/3)"), Is.EqualTo("1/2"));
        }
    }

    [TestCase("1/(sqrt(2)*sqrt(3) - sqrt(6) + t - t)", "divides by 0")]
    [TestCase("1/(sin(t)^2 + cos(t)^2 - 1)", "divides by 0")]
    [TestCase("(t - t)^(-1)", "divides by 0")]
    [TestCase("(t - t)^0", "'(t - t) ^ 0' has no value, since 0^0 has none.")]
    [TestCase("t^10001", "too large an exponent")]
    [TestCase("(1234567890123*t)^9000", "digits as an exact number")]
    public void RefusesWhatHasNoValueOrIsTooLarge(string expression, string message) => Assert.That(async () => await this.ReadAndWrite(expression), Throws.TypeOf<MathComputationException>().With.Message.Contains(message));

    [Test]
    public async Task RemembersTheDivisorsWithVariables()
    {
        foreach (var expression in new[] { "1/(t - 1)", "3/(2 - 2*t)", "1/sqrt(2)", "t^(-2)", "1/(1 + pi)", "1/sin(t)", "(t + 2)^0" })
            await this.ReadAndWrite(expression);

        Assert.That(this.reader.Divisors.Select(divisor => this.writer.Write(divisor).ToString()), Is.EqualTo(new[] { "t - 1", "t", "sin(t)", "t + 2" }));
    }

    [TestCase("sqrt(2)*sqrt(3) - sqrt(6)", true)]
    [TestCase("sqrt(2) - 1.41421356237309504880168872420969807856967187537694", false)]
    [TestCase("i/10^30", false)]
    [TestCase("t^2 - (t - 1)*(t + 1) - 1", true)]
    [TestCase("t - sqrt(2)", false)]
    [TestCase("pi^2 - 2*pi + 1", false)]
    [TestCase("t*pi - t*e*0", false)]
    public async Task IsCertainAboutArithmetic(string expression, bool isZero)
    {
        using (Assert.EnterMultipleScope())
        {
            Assert.That(await this.IsZero(expression), Is.EqualTo(isZero));
            Assert.That(this.zeroTest.IsCertain, Is.True);
        }
    }

    [TestCase("sin(1)^2 + cos(1)^2 - 1", true)]
    [TestCase("sin(1/10^20)", false)]
    [TestCase("pi - e", false)]
    [TestCase("sqrt(3 + 2*sqrt(2)) - 1 - sqrt(2)", true)]
    [TestCase("t*(sin(1)^2 + cos(1)^2 - 1)", true)]
    [TestCase("sin(t) - cos(t)", false)]
    [TestCase("sqrt(t^2) - t", false)]
    public async Task IsNotCertainAboutDigits(string expression, bool isZero)
    {
        using (Assert.EnterMultipleScope())
        {
            Assert.That(await this.IsZero(expression), Is.EqualTo(isZero));
            Assert.That(this.zeroTest.IsCertain, Is.False);
        }
    }

    [Test]
    public async Task IsCertainAboutAnIdentityWithAProof()
    {
        using (Assert.EnterMultipleScope())
        {
            Assert.That(await this.IsZero("sin(t)^2 + cos(t)^2 - 1"), Is.True);
            Assert.That(this.zeroTest.IsCertain, Is.True);
        }
    }

    [Test]
    public async Task AsksOnlyOnceAboutMultiples()
    {
        for (var factor = 1; factor <= MathLimits.MAX_DOUBTFUL_VALUES + 1; factor++)
            Assert.That(await this.IsZero($"{factor}*(sin(1)^2 + cos(1)^2 - 1)"), Is.True);
    }
}