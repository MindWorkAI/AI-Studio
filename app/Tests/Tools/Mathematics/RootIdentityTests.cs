using AIStudio.Tools.Mathematics;

using Microsoft.Extensions.Logging.Abstractions;

namespace AIStudio.Tests.Tools.Mathematics;

/// <summary>
/// Checks the exact proof that expressions with square roots, or with i, are 0.
/// </summary>
[TestFixture]
public sealed class RootIdentityTests
{
    private static readonly MathComputationService SERVICE = new(NullLogger<MathComputationService>.Instance);

    private static Task<bool> IsProvedZero(string expression) => SERVICE.ComputeAsync(_ => RootIdentity.IsProvedZero(MathExpressionReader.Read(expression, "expression")));

    [TestCase("sqrt(2)*sqrt(2) - 2")]
    [TestCase("((3 + sqrt(5))/2)^2 - 3*(3 + sqrt(5))/2 + 1")]
    [TestCase("1/(1 + sqrt(2)) - sqrt(2) + 1")]
    [TestCase("((1 + i*sqrt(3))/2)^6 - 1")]
    [TestCase("(1 + i)^(-8) - 1/16")]
    [TestCase("(sqrt(2) + sqrt(3) + sqrt(5))^2 - 10 - 2*sqrt(2)*sqrt(3) - 2*sqrt(2)*sqrt(5) - 2*sqrt(3)*sqrt(5)")]
    [TestCase("(a + sqrt(b))^3 - a^3 - 3*a^2*sqrt(b) - 3*a*b - b*sqrt(b)")]
    [TestCase("((s - sqrt(s^2 - 4*p))/2)*((s + sqrt(s^2 - 4*p))/2) - p")]
    [TestCase("1/(a + sqrt(b)) - (a - sqrt(b))/(a^2 - b)")]
    [TestCase("(sin(t) + sqrt(2))^2 - sin(t)^2 - 2*sqrt(2)*sin(t) - 2")]
    public async Task ProvesWhatIsZero(string expression) => Assert.That(await IsProvedZero(expression), Is.True);

    [TestCase("sqrt(2)*sqrt(2) - 3")]
    [TestCase("((1 + i*sqrt(3))/2)^5 - 1")]
    [TestCase("sqrt(2) - 1.41421356237309504880168872420969807856967187537694", Description = "Digits are no proof.")]
    [TestCase("sqrt(x)^2 - y")]
    [TestCase("sqrt(4) - 2", Description = "Only as true as sqrt(4) = -2, as far as this proof knows.")]
    [TestCase("(sqrt(2) - 1)/(sqrt(4) - 2) - (sqrt(2) - 1)/(sqrt(4) - 2)", Description = "It has no value.")]
    [TestCase("sqrt(1 + sqrt(2))^2 - 1 - sqrt(2)", Description = "One root is inside of the other.")]
    [TestCase("x - x", Description = "Without a root, this is up to RationalIdentity.")]
    public async Task SaysNothingAboutTheRest(string expression) => Assert.That(await IsProvedZero(expression), Is.False);

    [Test]
    public async Task GivesUpOnLargePowersOfFormulas() => Assert.That(await IsProvedZero("(a + b*sqrt(c))^1000 - (a + b*sqrt(c))^1000"), Is.False);
}