using AIStudio.Tools.Mathematics;

using AngouriMath;

using PeterO.Numbers;

namespace AIStudio.Tests.Tools.Mathematics;

[TestFixture]
public sealed class MathFormattingTests
{
    private static string Format(string value, int digits) => MathFormatting.FormatDecimal(EDecimal.FromString(value), digits);

    [Test]
    public void WritesDecimalsWithTheirSignificantDigits()
    {
        var quotient = Entity.Number.Rational.Create(547, 57576).EDecimal;
        using (Assert.EnterMultipleScope())
        {
            Assert.That(MathFormatting.FormatDecimal(quotient, 20), Is.EqualTo("0.0095004863137418368765"));
            Assert.That(MathFormatting.FormatDecimal(quotient, 3), Is.EqualTo("0.0095"), "0.00950 at three digits; trailing zeros are left out.");
            Assert.That(Format("0.5", 20), Is.EqualTo("0.5"));
            Assert.That(Format("120", 20), Is.EqualTo("120"));
            Assert.That(Format("1234567.891", 4), Is.EqualTo("1235000"));
            Assert.That(Format("-0.000001234", 20), Is.EqualTo("-0.000001234"));
            Assert.That(Format("0", 20), Is.EqualTo("0"));
        }
    }

    [Test]
    public void WritesVeryLargeAndVerySmallDecimalsInScientificNotation()
    {
        using (Assert.EnterMultipleScope())
        {
            Assert.That(Format("602214076000000000000000", 20), Is.EqualTo("6.02214076e+23"));
            Assert.That(Format("100000000000000000000", 20), Is.EqualTo("100000000000000000000"), "1e20 is still written out.");
            Assert.That(Format("1E-60", 20), Is.EqualTo("1e-60"));
            Assert.That(Format("-1.5E-7", 20), Is.EqualTo("-1.5e-7"));
        }
    }

    [Test]
    public void WritesValuesWithoutAMeaningAsTheToolsReadThem()
    {
        using (Assert.EnterMultipleScope())
        {
            Assert.That(MathFormatting.FormatDecimal(double.NaN, 15), Is.EqualTo("NaN"));
            Assert.That(MathFormatting.FormatDecimal(double.PositiveInfinity, 15), Is.EqualTo("+oo"));
            Assert.That(MathFormatting.FormatDecimal(EDecimal.NegativeInfinity, 15), Is.EqualTo("-oo"));
            Assert.That(MathFormatting.FormatDecimal(Math.PI, 15), Is.EqualTo("3.14159265358979"));
        }
    }

    [TestCase("0.0095004863137418368765")]
    [TestCase("-0.000001234")]
    [TestCase("6.02214076e+23")]
    [TestCase("-1.5e-7")]
    [TestCase("0")]
    [TestCase("120")]
    public void ReadsBackTheDecimalsItWrites(string text)
    {
        var isDecimal = MathFormatting.TryReadDecimal(text, out var value);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(isDecimal, Is.True);
            Assert.That(MathFormatting.FormatDecimal(value!, 100), Is.EqualTo(text));
        }
    }

    [TestCase("+2.50", "2.5")]
    [TestCase(".5", "0.5")]
    [TestCase("3.", "3")]
    [TestCase("1E3", "1000")]
    public void ReadsDecimalsAsAModelWritesThem(string text, string expected) => Assert.That(MathFormatting.TryReadDecimal(text, out var value) ? MathFormatting.FormatDecimal(value, 20) : null, Is.EqualTo(expected));

    [TestCase(null)]
    [TestCase("")]
    [TestCase(" 1")]
    [TestCase("1\n")]
    [TestCase("1/3")]
    [TestCase("1,5")]
    [TestCase("1.5 - 2i")]
    [TestCase("2i")]
    [TestCase("NaN")]
    [TestCase("+oo")]
    [TestCase("Infinity")]
    [TestCase("0x10")]
    [TestCase("\u0661")]
    [TestCase("1e")]
    [TestCase("1e1000000000")]
    public void ReadsNothingElseAsADecimal(string? text) => Assert.That(MathFormatting.TryReadDecimal(text, out _), Is.False);

    [Test]
    public void ReadsNoEndlessDecimal() => Assert.That(MathFormatting.TryReadDecimal(new('1', 201), out _), Is.False);

    /// <summary>
    /// A number may come from a file which somebody changed, so comparing it must not write all of its zeros out.
    /// </summary>
    [Test]
    [CancelAfter(5_000)]
    public void ComparesDecimalsOfAnySizeQuickly()
    {
        MathFormatting.TryReadDecimal("1e999999999", out var huge);
        MathFormatting.TryReadDecimal("-1e-999999999", out var tiny);
        MathFormatting.TryReadDecimal("12.5", out var number);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(huge!.CompareTo(number), Is.Positive);
            Assert.That(number!.CompareTo(tiny), Is.Positive);
            Assert.That(tiny!.CompareTo(huge), Is.Negative);
        }
    }

    [Test]
    public void CountsTheDigitsTwoValuesShare()
    {
        using (Assert.EnterMultipleScope())
        {
            Assert.That(MathFormatting.CountMatchingDigits(EDecimal.FromString("1.0000001"), EDecimal.FromString("1.0000002"), 20), Is.EqualTo(7));
            Assert.That(MathFormatting.CountMatchingDigits(EDecimal.FromString("0.99999"), EDecimal.FromString("1.00001"), 20), Is.EqualTo(4), "No digit is the same, but the values are close.");
            Assert.That(MathFormatting.CountMatchingDigits(EDecimal.FromString("2.5"), EDecimal.FromString("2.5"), 20), Is.EqualTo(20));
            Assert.That(MathFormatting.CountMatchingDigits(EDecimal.FromString("1"), EDecimal.FromString("-1"), 20), Is.Zero);
            Assert.That(MathFormatting.CountMatchingDigits(EDecimal.NaN, EDecimal.NaN, 20), Is.Zero);
        }
    }

    [Test]
    public void CountsTheDigitsOfComplexValuesTooSmallForADouble()
    {
        using var withoutDowncasting = MathS.Settings.DowncastingEnabled.Set(false);
        using (Assert.EnterMultipleScope())
        {
            Assert.That(MathFormatting.CountMatchingDigits(Imaginary("1.0001e-400"), Imaginary("1.0002e-400"), 20), Is.EqualTo(4));
            Assert.That(MathFormatting.CountMatchingDigits(Imaginary("1e-400"), Imaginary("-1e-400"), 20), Is.Zero, "As doubles, both are 0.");
            Assert.That(MathFormatting.CountMatchingDigits(Imaginary("1e-400"), Imaginary("1e-400"), 20), Is.EqualTo(20));
        }

        return;

        static Entity.Number.Complex Imaginary(string value) => Entity.Number.Complex.Create(Entity.Number.Integer.Zero, Entity.Number.Real.Create(EDecimal.FromString(value)));
    }

    [Test]
    public void RefusesAResultBeyondTheLimit()
    {
        var text = new string('1', MathLimits.MAX_RESULT_LENGTH + 1);
        using (Assert.EnterMultipleScope())
        {
            Assert.That(MathFormatting.EnsureLength(new string('1', MathLimits.MAX_RESULT_LENGTH), "The result"), Has.Length.EqualTo(MathLimits.MAX_RESULT_LENGTH));
            Assert.That(() => MathFormatting.EnsureLength(text, "The result"), Throws.InstanceOf<MathComputationException>().With.Message.EqualTo("The result has 20,001 characters, but at most 20,000 are returned."));
            Assert.That(MathFormatting.ToLatex(MathExpressionReader.Read("547 / 57576", "expression"), "The LaTeX"), Is.EqualTo(@"\frac{547}{57576}"));
            Assert.That(MathFormatting.ToText(MathExpressionReader.Read("x^3/(e^x-1)", "expression"), "The result"), Is.EqualTo("x ^ 3 / (e ^ x - 1)"));
        }
    }
}