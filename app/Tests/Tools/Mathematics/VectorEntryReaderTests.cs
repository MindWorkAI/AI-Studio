using AIStudio.Tools.Mathematics;

using Microsoft.Extensions.Logging.Abstractions;

namespace AIStudio.Tests.Tools.Mathematics;

/// <summary>
/// Checks what counts as an entry of a vector, and which entries are real.
/// </summary>
[TestFixture]
public sealed class VectorEntryReaderTests
{
    private const string NAME = "vectors, entry 3 of vector 1";

    private static readonly MathComputationService SERVICE = new(NullLogger<MathComputationService>.Instance);

    private static async Task<string> Read(string text) => await SERVICE.ComputeAsync(_ => VectorEntryReader.Read(text, NAME).Stringize());

    private static async Task<string> Refusal(string text) => (await Assert.ThrowsAsync<MathComputationException>(() => Read(text)))!.Message;

    [TestCase("1/3", "1 / 3")]
    [TestCase("0.1", "1/10")]
    [TestCase("-sqrt(2)", "-sqrt(2)")]
    [TestCase("a*sin(x)", "a * sin(x)")]
    [TestCase("max(a, 3)", "max(a, 3)")]
    [TestCase("x/x", "x / x")]
    [TestCase("(-8)^(1/3)", "-2")]
    [TestCase("(-8)^(1/3)*x + i", "(-2) * x + i")]
    [TestCase("2 + sin(1/10^20)", "2 + sin(1 / 10 ^ 20)")]
    public async Task ReadsAnEntryAsWritten(string text, string expected) => Assert.That(await Read(text), Is.EqualTo(expected));

    [TestCase("x = 1")]
    [TestCase("x > 0")]
    [TestCase("true")]
    [TestCase("[1, 2]")]
    [TestCase("{1, 2}")]
    [TestCase("piecewise(1 provided x > 0)")]
    public async Task RefusesWhatIsNoNumber(string text) => Assert.That(await Refusal(text), Does.StartWith($"Argument '{NAME}' contains '").And.EndsWith("', but an entry of a vector and a coefficient are single numbers or formulas for them."));

    [TestCase("integral(x, x, 0, 1)")]
    [TestCase("2*derivative(x^2, x)")]
    [TestCase("limit(sin(x)/x, x, 0)")]
    public async Task RefusesACalculation(string text) => Assert.That(await Refusal(text), Does.StartWith($"Argument '{NAME}' contains '").And.Contain("is no entry of a vector and no coefficient, only its result is."));

    [TestCase("+oo")]
    [TestCase("1/0")]
    [TestCase("x/0")]
    [TestCase("ln(0)")]
    [TestCase("tan(pi/2)")]
    [TestCase("max(sqrt(2), sqrt(3))")]
    public async Task RefusesWhatHasNoFiniteValue(string text) => Assert.That(await Refusal(text), Does.StartWith($"Argument '{NAME}' is '").And.EndsWith("', which has no finite value the tool can compute as a single number."));

    [Test]
    public async Task KeepsTheRefusalsOfTheReaderAndTheGuards()
    {
        using (Assert.EnterMultipleScope())
        {
            Assert.That(await Refusal("2x"), Does.StartWith($"Argument '{NAME}' has no operator between '2' and 'x'"));
            Assert.That(await Refusal("dot(1, 2)"), Is.EqualTo($"Argument '{NAME}' uses the function 'dot', which the tool does not support."));
            Assert.That(await Refusal(string.Empty), Is.EqualTo($"Argument '{NAME}' is empty."));
            Assert.That(await Refusal("9^9^9"), Does.Contain("would have about 369,693,100 digits"));
        }
    }

    [TestCase("1/3", true)]
    [TestCase("x", true)]
    [TestCase("sqrt(2)*x + pi", true)]
    [TestCase("(-8)^(1/3)", true)]
    [TestCase("i^2", true)]
    [TestCase("e^(i*pi)*sqrt(2)", true)]
    [TestCase("i", false)]
    [TestCase("x + i", false)]
    [TestCase("sqrt(-2)*x", false)]
    [TestCase("ln(-1)", false)]
    [TestCase("(-2)^(1/3)", false)]
    public async Task KnowsWhetherAnEntryIsReal(string text, bool isReal) => Assert.That(await SERVICE.ComputeAsync(_ => VectorEntryReader.IsReal(VectorEntryReader.Read(text, NAME))), Is.EqualTo(isReal));
}