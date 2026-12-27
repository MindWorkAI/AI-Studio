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
    public async Task TellsTheSignFromRounding(string expression, int sign) => Assert.That(await SERVICE.ComputeAsync(_ => NumericEvaluator.SignOf(MathExpressionReader.Read(expression, "expression"))), Is.EqualTo(sign));
}