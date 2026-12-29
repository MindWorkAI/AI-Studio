using AIStudio.Tools.Mathematics;

using Microsoft.Extensions.Logging.Abstractions;

namespace AIStudio.Tests.Tools.Mathematics;

/// <summary>
/// Checks the sign of a number. CalculateToolTests cover its value.
/// </summary>
[TestFixture]
public sealed class NumericEvaluatorTests
{
    private static readonly MathComputationService SERVICE = new(NullLogger<MathComputationService>.Instance);

    [TestCase("1/3 - 2/6", 0)]
    [TestCase("-1/10^600", -1)]
    [TestCase("sqrt(2) - 1.41421356", 1)]
    [TestCase("1.41421357 - sqrt(2)", 1)]
    [TestCase("sin(pi)", 0)]
    [TestCase("exp(-3000)", 1)]
    [TestCase("-exp(-3000)", -1)]
    [TestCase("sqrt(5 + 2*sqrt(6)) - sqrt(2) - sqrt(3)", 0)]
    [TestCase("arccos(10^20/sqrt(10^40 + 1))", 1)]
    [TestCase("arccos(10^20/sqrt(10^40 + 1)) - arctan(1/10^20)", 0)]
    [TestCase("sin(1/10^20) - 1/10^20", -1)]
    [TestCase("tan(1/(1/pi))", 0)]
    [TestCase("cotan(1/(2/pi))", 0)]
    public async Task TellsTheSignFromRounding(string expression, int sign) => Assert.That(await SERVICE.ComputeAsync(_ => NumericEvaluator.SignOf(MathExpressionReader.Read(expression, "expression"))), Is.EqualTo(sign));

    [TestCase("1/3 - 2/6", true)]
    [TestCase("i/10^600", false)]
    [TestCase("i*sqrt(2)", false)]
    [TestCase("i*sqrt(2) - sqrt(-2)", true)]
    [TestCase("sqrt(2) + i/10^30 - sqrt(2)", false)]
    [TestCase("e^(i*pi) + 1", true)]
    [TestCase("i*exp(-3000)", false)]
    [TestCase("sin(1)^2 + cos(1)^2 - 1", true)]
    [TestCase("sin(1/10^20) - 1/10^20", false)]
    [TestCase("sqrt(5 + 2*sqrt(6)) - sqrt(2) - sqrt(3)", true)]
    [TestCase("ln(0)", false)]
    public async Task TellsComplexNumbersFromZero(string expression, bool isZero) => Assert.That(await SERVICE.ComputeAsync(_ => NumericEvaluator.IsZero(MathExpressionReader.Read(expression, "expression"), new())), Is.EqualTo(isZero));

    /// <summary>
    /// A root of x^4 + x + 1, written by the formula in two ways. Rounding once chose another root in one of them, depending on the precision.
    /// </summary>
    [Test]
    public async Task ChoosesTheSameRootWithEachPrecision([Values(50, 73, 100, 157, 400)] int precision)
    {
        const string CUBE = "((1/16 + sqrt(-229/6912))^(1/3) + 1/(3*(1/16 + sqrt(-229/6912))^(1/3)))";
        const string FIRST = $"(sqrt(2*{CUBE}) - sqrt(-(2*{CUBE} + 2/sqrt(2*{CUBE}))))/2";
        const string SECOND = $"sqrt({CUBE}/2) - sqrt(-{CUBE}/2 - 1/(2*sqrt(2*{CUBE})))";
        var distance = await SERVICE.ComputeAsync(_ => NumericCheck.DistanceBetween(
            NumericEvaluator.EvaluateAt(MathExpressionReader.Read(FIRST, "expression"), precision),
            NumericEvaluator.EvaluateAt(MathExpressionReader.Read(SECOND, "expression"), precision),
            PrecisionContexts.Of(precision)).ToDouble());
        Assert.That(distance, Is.LessThan(1e-40));
    }

    [Test]
    public async Task CountsOnlyTheNumbersWhichNeedManyDigits()
    {
        var doubtfulValues = new DoubtfulValues();
        await SERVICE.ComputeAsync(_ =>
        {
            for (var number = 0; number < MathLimits.MAX_DOUBTFUL_VALUES; number++)
            {
                NumericEvaluator.IsZero(MathExpressionReader.Read($"sin({number + 1})", "expression"), doubtfulValues);
                doubtfulValues.Count();
            }

            return NumericEvaluator.IsZero(MathExpressionReader.Read("sin(100)", "expression"), doubtfulValues);
        });

        using (Assert.EnterMultipleScope())
        {
            Assert.That(doubtfulValues.HasLeft, Is.False);
            Assert.That(async () => await SERVICE.ComputeAsync(_ => NumericEvaluator.IsZero(MathExpressionReader.Read("e^(i*pi) + 1", "expression"), doubtfulValues)), Throws.TypeOf<MathComputationException>().With.Message.Contains($"More than {MathLimits.MAX_DOUBTFUL_VALUES} values"));
        }
    }
}