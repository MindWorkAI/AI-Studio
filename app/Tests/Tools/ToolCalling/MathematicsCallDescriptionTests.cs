using AIStudio.Tools.Mathematics;
using AIStudio.Tools.ToolCallingSystem.ToolCallingImplementations.Mathematics;

using Microsoft.Extensions.Logging.Abstractions;

using static AIStudio.Tests.Tools.ToolCalling.DescribedToolCall;

namespace AIStudio.Tests.Tools.ToolCalling;

/// <summary>
/// Checks what the confirmations of Calculate and Compute Symbolically say the call is about to do.
/// </summary>
/// <remarks>
/// Both show the expression as the model wrote it, and every argument which changes the result in a sentence of
/// its own, such as the bounds of an integral or the side from which a limit approaches.
/// </remarks>
[TestFixture]
public sealed class MathematicsCallDescriptionTests
{
    private static readonly MathComputationService SERVICE = new(NullLogger<MathComputationService>.Instance);
    private static readonly CalculateTool CALCULATE = new(SERVICE);
    private static readonly ComputeSymbolicallyTool COMPUTE_SYMBOLICALLY = new(SERVICE, NullLogger<ComputeSymbolicallyTool>.Instance);

    [TestCase("""{"expression":"547 / 57576"}""", "The AI wants to calculate '[547 / 57576]' to [20] significant digits.")]
    [TestCase("""{"expression":"integral(x^3/(e^x - 1), x, 0, +oo) = pi^4/15","digits":50}""", "The AI wants to calculate '[integral(x^3/(e^x - 1), x, 0, +oo) = pi^4/15]' to [50] significant digits.")]
    public async Task ACalculationNamesItsExpressionAndDigits(string argumentsJson, string expected)
    {
        var description = await CALCULATE.DescribeCallAsync(Arguments(argumentsJson), Context());

        Assert.That(Show(description), Is.EqualTo(expected));
    }

    [Test]
    public void TooManyDigitsAreRefusedHereAsWell() =>
        Assert.That(async () => await CALCULATE.DescribeCallAsync(Arguments("""{"expression":"pi","digits":101}"""), Context()), Throws.ArgumentException);

    [TestCase("""{"operation":"simplify","expression":"sin(x)^2 + cos(x)^2"}""", "The AI wants to simplify '[sin(x)^2 + cos(x)^2]'.")]
    [TestCase("""{"operation":"expand","expression":"(a + b)^3"}""", "The AI wants to expand '[(a + b)^3]'.")]
    [TestCase("""{"operation":"factor","expression":"x^2 - 1"}""", "The AI wants to factor '[x^2 - 1]'.")]
    [TestCase("""{"operation":"differentiate","expression":"x^2 * y","variable":"y"}""", "The AI wants to differentiate '[x^2 * y]' with respect to '[y]'.")]
    [TestCase("""{"operation":"differentiate","expression":"sin(x)","order":3}""", "The AI wants to differentiate '[sin(x)]' with respect to its only variable. The AI wants the derivative of order [3].")]
    [TestCase("""{"operation":"integrate","expression":"x^2","variable":"x","lower_bound":"0","upper_bound":"1"}""", "The AI wants to integrate '[x^2]' with respect to '[x]'. The integral is to run from '[0]' to '[1]'.")]
    [TestCase("""{"operation":"integrate","expression":"e^x"}""", "The AI wants to integrate '[e^x]' with respect to its only variable. The AI wants an antiderivative, without bounds.")]
    [TestCase("""{"operation":"limit","expression":"sin(x)/x","variable":"x","approach":"0"}""", "The AI wants the limit of '[sin(x)/x]' as '[x]' approaches '[0]'.")]
    [TestCase("""{"operation":"limit","expression":"1/x","approach":"0","direction":"left"}""", "The AI wants the limit of '[1/x]' as its only variable approaches '[0]'. The variable is to approach the point from the left, from smaller values.")]
    [TestCase("""{"operation":"limit","expression":"1/x","approach":"0","direction":"right"}""", "The AI wants the limit of '[1/x]' as its only variable approaches '[0]'. The variable is to approach the point from the right, from larger values.")]
    [TestCase("""{"operation":"solve","expression":"x^2 = 2","variable":"x"}""", "The AI wants to solve '[x^2 = 2]' for '[x]'.")]
    [TestCase("""{"operation":"solve","expression":"x^2 = 2"}""", "The AI wants to solve '[x^2 = 2]' for its only variable.")]
    [TestCase("""{"operation":"check_identity","expression":"sqrt(x^2) = x","domain":"real"}""", "The AI wants to prove or refute '[sqrt(x^2) = x]' for all real numbers.")]
    [TestCase("""{"operation":"check_identity","expression":"sqrt(x^2) = x","domain":"complex"}""", "The AI wants to prove or refute '[sqrt(x^2) = x]' for all complex numbers.")]
    public void EveryOperationIsNamedWithWhatChangesItsResult(string argumentsJson, string expected)
    {
        var description = ComputeSymbolicallyTool.DescribeRequest(ComputeSymbolicallyTool.ReadRequest(Arguments(argumentsJson)));

        Assert.That(Show(description), Is.EqualTo(expected));
    }

    [Test]
    public void AnArgumentWhichTheOperationDoesNotUseIsRefusedHereAsWell() =>
        Assert.That(async () => await COMPUTE_SYMBOLICALLY.DescribeCallAsync(Arguments("""{"operation":"simplify","expression":"x","variable":"x"}"""), Context()), Throws.ArgumentException);
}