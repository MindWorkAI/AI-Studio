using AIStudio.Tools.Mathematics;

using Microsoft.Extensions.Logging.Abstractions;

namespace AIStudio.Tests.Tools.Mathematics;

/// <summary>
/// Checks which entries of vectors and matrices are real.
/// </summary>
[TestFixture]
public sealed class RealEntryTestTests
{
    private static readonly MathComputationService SERVICE = new(NullLogger<MathComputationService>.Instance);

    private static async Task<bool> IsReal(string text, DoubtfulValues doubtfulValues) => await SERVICE.ComputeAsync(token => new RealEntryTest(doubtfulValues, NullLogger.Instance, token).IsReal(VectorEntryReader.Read(text, "matrix")));

    private static DoubtfulValues NoneLeft()
    {
        var doubtfulValues = new DoubtfulValues();
        while (doubtfulValues.HasLeft)
            doubtfulValues.Count();

        return doubtfulValues;
    }

    [TestCase("1/3", true)]
    [TestCase("x", true)]
    [TestCase("sqrt(2)*x + pi", true)]
    [TestCase("(-8)^(1/3)", true)]
    [TestCase("i^2", true)]
    [TestCase("sqrt(-2)*sqrt(-3)", true)]
    [TestCase("(-1/2 + i*sqrt(3)/2)^3", true)]
    [TestCase("i", false)]
    [TestCase("x + i", false)]
    [TestCase("sqrt(-2)*x", false)]
    [TestCase("1 + i/10^30", false)]
    [TestCase("sqrt(2) + i/10^30", false)]
    [TestCase("sqrt(2) + i/10^500", false)]
    public async Task DecidesExactlyAboutRoots(string text, bool isReal) => Assert.That(await IsReal(text, NoneLeft()), Is.EqualTo(isReal));

    [TestCase("sin(1) + ln(2)", true)]
    [TestCase("ln(-1)", false)]
    [TestCase("(-2)^(1/3)", false)]
    [TestCase("sqrt(2) + i*exp(-70)", false)]
    [TestCase("exp(-70)*i + 1", false)]
    [TestCase("e^(i*pi)*sqrt(2) + i*exp(-70)", false)]
    public async Task DecidesByAFewDigits(string text, bool isReal) => Assert.That(await IsReal(text, NoneLeft()), Is.EqualTo(isReal));

    [TestCase("e^(i*pi)*sqrt(2)", true)]
    [TestCase("e^(i*pi) + 1", true)]
    [TestCase("e^(i*pi)*sqrt(2) + i*exp(-200)", false)]
    public async Task DecidesByManyDigits(string text, bool isReal)
    {
        using (Assert.EnterMultipleScope())
        {
            Assert.That(await IsReal(text, new()), Is.EqualTo(isReal));
            Assert.That(async () => await IsReal(text, NoneLeft()), Throws.TypeOf<MathComputationException>(), "It counts as a doubtful value.");
        }
    }

    [Test]
    public async Task CountsTheSameEntryOnce()
    {
        var answers = await SERVICE.ComputeAsync(token =>
        {
            var test = new RealEntryTest(new(), NullLogger.Instance, token);
            return Enumerable.Range(0, 100).Select(_ => test.IsReal(VectorEntryReader.Read("e^(i*pi)*sqrt(2)", "matrix"))).ToList();
        });

        Assert.That(answers, Is.All.True);
    }
}