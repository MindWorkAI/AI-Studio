using AIStudio.Tools.Mathematics;
using AIStudio.Tools.Mathematics.NumericalMatrices;

namespace AIStudio.Tests.Tools.Mathematics.NumericalMatrices;

/// <summary>
/// Checks that a number of a numerical result shows its certain digits, and no other one.
/// </summary>
[TestFixture]
public sealed class NumericalDecimalsTests
{
    [TestCase(1.0, 1e-5, 5)]
    [TestCase(9.9, 1e-5, 5)]
    [TestCase(1.0, 4.9e-5, 5)]
    [TestCase(1.0, 5.1e-5, 4)]
    [TestCase(-123.456, 1e-3, 5)]
    [TestCase(1.0, 0.0, 15)]
    [TestCase(1.0, 1e-300, 15)]
    [TestCase(1.0, 0.11, 1)]
    [TestCase(1.0, 0.51, 0)]
    [TestCase(1.0, 5.0, 0)]
    [TestCase(0.0, 0.0, 0)]
    [TestCase(1e-320, 5e-324, 3)]
    [TestCase(1.7e308, 1e300, 8)]
    public void CountsTheCertainDigits(double value, double error, int expected) => Assert.That(NumericalDecimals.CountCertainDigits(value, error), Is.EqualTo(expected));

    [TestCase(2.0, 0.0, 1e-15, 15, "2.00000000000000")]
    [TestCase(2.0, 0.0, 1e-15, 4, "2.000")]
    [TestCase(1.0 / 3, 0.0, 1e-9, 15, "0.33333333")]
    [TestCase(0.5, -1.25, 1e-3, 15, "0.50 - 1.25i")]
    [TestCase(-3.0, 4.0, 1e-3, 15, "-3.00 + 4.00i")]
    [TestCase(1e-17, 1.0, 1e-3, 15, "1.00i")]
    [TestCase(1e-17, -1.0, 1e-3, 15, "-1.00i")]
    [TestCase(1.0, 1e-17, 1e-3, 15, "1.00")]
    [TestCase(1e-17, -1e-17, 1e-3, 15, "0")]
    [TestCase(-0.0, 0.0, 0.0, 15, "0")]
    [TestCase(12_345.678, 0.0, 1.0, 15, "1.235e+4")]
    public void WritesOnlyCertainDigits(double real, double imaginary, double error, int maxDigits, string expected) => Assert.That(NumericalDecimals.Format(real, imaginary, error, maxDigits), Is.EqualTo(expected));

    [TestCase(0.0, "0")]
    [TestCase(2.31e-14, "2.4e-14")]
    [TestCase(2.3e-14, "2.3e-14")]
    [TestCase(0.0999, "0.1")]
    [TestCase(1_234.0, "1300")]
    [TestCase(123_456.0, "1.3e+5")]
    public void NeverSaysThatAnErrorIsSmallerThanItIs(double error, string expected) => Assert.That(NumericalDecimals.FormatError(error), Is.EqualTo(expected));

    [TestCase(1.26e15, "1.2e+15")]
    [TestCase(9.96, "9.5")]
    [TestCase(2.0, "2")]
    public void NeverSaysThatALowerBoundIsHigherThanItIs(double bound, string expected) => Assert.That(NumericalDecimals.FormatLowerBound(bound), Is.EqualTo(expected));

    /// <summary>
    /// Somebody who computes with a stored decimal has to know how far it is from the true number, not from the one before it was written.
    /// </summary>
    [Test]
    public void TheErrorOfADecimalCoversItsRounding()
    {
        var random = new Random(20261230);
        using (Assert.EnterMultipleScope())
        {
            for (var round = 0; round < 2_000; round++)
            {
                var value = (random.NextDouble() - 0.5) * Math.Pow(10, random.Next(-20, 20));
                var error = Math.Abs(value) * Math.Pow(10, random.Next(-17, 2)) * random.NextDouble();
                Assert.That(MathFormatting.TryReadDouble(NumericalDecimals.Format(value, 0, error, NumericalDecimals.DIGITS), out var written), Is.True);
                var rounding = Math.BitIncrement(Math.Abs(value)) - Math.Abs(value);
                Assert.That(Math.Abs(written - value) + error, Is.LessThanOrEqualTo(NumericalDecimals.ErrorOfDecimal(value, error) * (1 + 1e-9) + rounding), $"{value} with the error {error}");
            }
        }
    }

    [TestCase(1.0, 1, "1")]
    [TestCase(1.0, 3, "1.00")]
    [TestCase(-9.96, 2, "-10")]
    [TestCase(9.96, 1, "1e+1")]
    [TestCase(123.0, 3, "123")]
    [TestCase(1_234.0, 3, "1.23e+3")]
    [TestCase(0.000_001_5, 2, "0.0000015")]
    [TestCase(-0.000_000_15, 2, "-1.5e-7")]
    [TestCase(6.022_140_76e23, 9, "6.02214076e+23")]
    [TestCase(5e-324, 1, "5e-324")]
    [TestCase(0.1, 17, "0.10000000000000001")]
    public void ADecimalHasAsManyDigitsAsAreCertain(double value, int digits, string expected) => Assert.That(MathFormatting.FormatCertainDigits(value, digits), Is.EqualTo(expected));

    [TestCase(1.5, 0)]
    [TestCase(-2.25e-30, 0)]
    [TestCase(0, 0)]
    [TestCase(0, 1)]
    [TestCase(0, -3.5e+25)]
    [TestCase(-1.25e-9, 2.5e+40)]
    [TestCase(1e+300, -1e-300)]
    public void ADecimalIsReadBack(double real, double imaginary)
    {
        var isRead = NumericalDecimals.TryRead(NumericalDecimals.Format(real, imaginary, 0, NumericalDecimals.DIGITS), out var readReal, out var readImaginary);
        Assert.That((isRead, readReal, readImaginary), Is.EqualTo((true, real, imaginary)));
    }

    [TestCase("1.500 - 2.250i", "1.500", "-2.250")]
    [TestCase("-1e+400 + 3i", "-1e+400", "3")]
    [TestCase("-2.0i", "0", "-2.0")]
    [TestCase("12345678901234567890.123", "12345678901234567890.123", "0")]
    public void ADecimalIsSplitWithoutLosingADigit(string text, string expectedReal, string expectedImaginary)
    {
        NumericalDecimals.Split(text, out var real, out var imaginary);
        Assert.That(new[] { real, imaginary }, Is.EqualTo(new[] { expectedReal, expectedImaginary }));
    }

    [TestCase("")]
    [TestCase("i")]
    [TestCase("1 +")]
    [TestCase("1 + i")]
    [TestCase("1 * 2i")]
    [TestCase("1 + 2")]
    [TestCase("1+2i")]
    [TestCase("x + 2i")]
    [TestCase("1/3")]
    [TestCase("NaN")]
    [TestCase("+oo")]
    public void WhatIsNoDecimalIsNotReadAsOne(string text) => Assert.That(NumericalDecimals.TryRead(text, out _, out _), Is.False);
}