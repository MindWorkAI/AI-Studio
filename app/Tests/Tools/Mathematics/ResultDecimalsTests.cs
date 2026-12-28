using System.Globalization;

using AIStudio.Tools.Mathematics;

using AngouriMath;

using Microsoft.Extensions.Logging.Abstractions;

namespace AIStudio.Tests.Tools.Mathematics;

/// <summary>
/// Checks the decimals of exact results, and what the issues say about uncertain ones.
/// </summary>
[TestFixture]
public sealed class ResultDecimalsTests
{
    /// <summary>
    /// The difference of two forms of the same angle. It is 0, but its digits are nothing but rounding.
    /// </summary>
    private const string UNCERTAIN = "arccos(10^12/sqrt(10^24+1)) - arctan(1/10^12)";

    private static readonly MathComputationService SERVICE = new(NullLogger<MathComputationService>.Instance);

    private readonly List<string> issues = [];

    [SetUp]
    public void ForgetTheIssues() => this.issues.Clear();

    private async Task<DecimalTexts> Decimals(params string[] values) => await SERVICE.ComputeAsync(token =>
    {
        Entity[] read = [..values.Select(value => MathExpressionReader.Read(value, "expression"))];
        return new ResultDecimals(new(), this.issues, token).Of(read, index => $"Entry {index + 1}");
    });

    [Test]
    public async Task GivesNoDecimalsWhenTooManyValuesTakeManyDigits()
    {
        // Each value is a different one, and 0 only by its digits:
        var decimals = await this.Decimals([..Enumerable.Range(1, MathLimits.MAX_DOUBTFUL_VALUES + 1).Select(number => string.Create(CultureInfo.InvariantCulture, $"e^(i*{number}) * e^(-i*{number}) - 1"))]);
        using (Assert.EnterMultipleScope())
        {
            Assert.That(decimals.Texts, Is.Empty);
            Assert.That(decimals.RoundedTexts, Is.Empty);
            Assert.That(this.issues, Has.Count.EqualTo(1));
            Assert.That(this.issues[0], Does.StartWith($"The result comes without decimals, since more than {MathLimits.MAX_DOUBTFUL_VALUES} values"));
        }
    }

    [Test]
    public async Task TellsATinyValueFromZero()
    {
        var decimals = await this.Decimals("sin(1/10^300)", "1 + sin(1/10^20)*i", "e^(i*1) * e^(-i*1) - 1");
        using (Assert.EnterMultipleScope())
        {
            Assert.That(decimals.RoundedTexts, Is.EqualTo(new[] { "1e-300", "1 + 1e-20i", "0" }));
            Assert.That(this.issues, Has.Count.EqualTo(1));
            Assert.That(this.issues[0], Does.StartWith("Entry 3: The value evaluates to 0 with 400 digits, but the tool cannot show that it is exactly 0"));
        }
    }

    [Test]
    public async Task RoundsBothDecimalsFromTheSameValue()
    {
        var decimals = await this.Decimals("2/3", "0.12345", "sqrt(2)");
        using (Assert.EnterMultipleScope())
        {
            Assert.That(decimals.Texts[0], Is.EqualTo("0.666666666666667"));
            Assert.That(decimals.RoundedTexts, Is.EqualTo(new[] { "0.6667", "0.1234", "1.414" }), "Half a digit goes to the even one.");
            Assert.That(decimals.Digits, Is.EqualTo(ResultDecimals.DIGITS));
            Assert.That(this.issues, Is.Empty);
        }
    }

    [TestCase(3, 3)]
    [TestCase(4, 4)]
    [TestCase(8, 4)]
    public async Task NamesOnlySomeOfManyUncertainValues(int count, int expected)
    {
        await this.Decimals(["1", ..Enumerable.Repeat(UNCERTAIN, count)]);
        using (Assert.EnterMultipleScope())
        {
            Assert.That(this.issues, Has.Count.EqualTo(expected));
            Assert.That(this.issues[0], Does.StartWith("Entry 2: "));
            Assert.That(this.issues[2], Does.StartWith("Entry 4: "));
            Assert.That(this.issues[^1], count > 3 ? Does.StartWith($"There is something uncertain about {count - 3} more of the decimals.") : Does.StartWith("Entry 4: "));
        }
    }
}