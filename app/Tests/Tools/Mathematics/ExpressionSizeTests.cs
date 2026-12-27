using System.Globalization;

using AIStudio.Tools.Mathematics;

namespace AIStudio.Tests.Tools.Mathematics;

/// <summary>
/// Checks that the size of an expression grows with the work it takes, and not only with its nodes.
/// </summary>
[TestFixture]
public sealed class ExpressionSizeTests
{
    private static long SizeOf(string expression) => ExpressionSize.Of(MathExpressionReader.Read(expression, "expression"));

    [Test]
    public void CountsNumbersVariablesAndOperations()
    {
        using (Assert.EnterMultipleScope())
        {
            Assert.That(SizeOf("7"), Is.EqualTo(1));
            Assert.That(SizeOf("x + 1"), Is.EqualTo(3));
            Assert.That(SizeOf("sin(x) * y"), Is.EqualTo(4));
        }
    }

    [Test]
    public void CountsAPowerWithVariablesAsTheProductItStandsFor()
    {
        using (Assert.EnterMultipleScope())
        {
            Assert.That(SizeOf("(x + 1)^50"), Is.EqualTo(5 + 50));
            Assert.That(SizeOf("(x + 1)^(-50)"), Is.EqualTo(SizeOf("(x + 1)^50")).Within(2), "A negative exponent takes as long.");
            Assert.That(SizeOf("2^50"), Is.EqualTo(3), "Without variables, a power is a number at once.");
            Assert.That(SizeOf("x^(10^30)"), Is.LessThan(1_100_000).And.GreaterThan(1), "A huge exponent does not overflow.");
        }
    }

    [Test]
    public void CountsWhatAProductOfSumsExpandsTo()
    {
        var nineTerms = string.Join(" + ", Enumerable.Range(1, 9).Select(number => string.Create(CultureInfo.InvariantCulture, $"sqrt({number + 10})")));
        using (Assert.EnterMultipleScope())
        {
            Assert.That(SizeOf($"({nineTerms}) * ({nineTerms})"), Is.EqualTo(2 * SizeOf(nineTerms) + 1 + 81));
            Assert.That(SizeOf($"3 * ({nineTerms})"), Is.EqualTo(SizeOf(nineTerms) + 2), "A single factor keeps the number of terms.");
        }
    }
}