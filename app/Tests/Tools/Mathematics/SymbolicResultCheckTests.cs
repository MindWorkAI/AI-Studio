using AIStudio.Tools.Mathematics;

using AngouriMath;
using AngouriMath.Core;

using Microsoft.Extensions.Logging.Abstractions;

namespace AIStudio.Tests.Tools.Mathematics;

/// <summary>
/// Checks what SymbolicResultCheck says about a result and its parts. ComputeSymbolicallyToolTests cover its other checks.
/// </summary>
[TestFixture]
public sealed class SymbolicResultCheckTests
{
    private static readonly MathComputationService SERVICE = new(NullLogger<MathComputationService>.Instance);

    private static Entity Read(string text) => MathExpressionReader.Read(text, "expression");

    private static async Task<SymbolicVerification> Check(string left, string right, Domain domain, List<string> issues) => await SERVICE.ComputeAsync(_ =>
        new SymbolicResultCheck(domain, issues, NullLogger.Instance).Holds(Read(left), Read(right), "Entry 3 of the result", "the entry before simplifying it", "the simplified entry"));

    [Test]
    public async Task AnIssueNamesWhatWasChecked()
    {
        var issues = new List<string>();
        var number = await Check("1/2 + 1/3", "2/3", Domain.Real, issues);
        var variable = await Check("x + x", "3*x", Domain.Real, issues);
        using (Assert.EnterMultipleScope())
        {
            Assert.That(number, Is.EqualTo(SymbolicVerification.FAILED));
            Assert.That(variable, Is.EqualTo(SymbolicVerification.FAILED));
            Assert.That(issues, Has.Count.EqualTo(2));
            Assert.That(issues[0], Does.StartWith("Entry 3 of the result does not hold: the entry before simplifying it is ").And.Contain(", and the simplified entry "));
            Assert.That(issues[1], Does.StartWith("Entry 3 of the result does not hold for x = "));
        }
    }

    [Test]
    public async Task ComplexNumbersNeedTheComplexDomain()
    {
        // Over the real numbers, sqrt(-2)*x has no value, so nothing is said about it, not even about a wrong result:
        var issues = new List<string>();
        var overRealNumbers = await Check("3*(sqrt(-2)*x - 1)", "sqrt(-2)*x", Domain.Real, issues);
        var hasIssueOverRealNumbers = issues.Count > 0;
        var wrong = await Check("3*(sqrt(-2)*x - 1)", "sqrt(-2)*x", Domain.Complex, issues);
        var right = await Check("3*(sqrt(-2)*x - 1)", "3*sqrt(-2)*x - 3", Domain.Complex, issues);
        using (Assert.EnterMultipleScope())
        {
            Assert.That(overRealNumbers, Is.Not.EqualTo(SymbolicVerification.PROVED));
            Assert.That(hasIssueOverRealNumbers, Is.False);
            Assert.That(wrong, Is.EqualTo(SymbolicVerification.FAILED));
            Assert.That(right, Is.EqualTo(SymbolicVerification.PROVED));
            Assert.That(issues, Has.Count.EqualTo(1));
        }
    }

    [TestCase("(2*3 - 3*5)*1 + (3*4 - 1*6)*2 + (1*5 - 2*4)*4", Domain.Real)]
    [TestCase("(3 - i*x)*sqrt(-2) + (i - 3*sqrt(-2))*1 + (sqrt(-2)*x + 1)*i", Domain.Complex)]
    public async Task AWrongCrossProductHasNoRightAngle(string productWithTheVector, Domain domain)
    {
        // Each of them is the dot product of a vector and its cross product with another one, in which one sign or number is wrong:
        var issues = new List<string>();
        var verification = await Check(productWithTheVector, "0", domain, issues);
        using (Assert.EnterMultipleScope())
        {
            Assert.That(verification, Is.EqualTo(SymbolicVerification.FAILED));
            Assert.That(issues, Has.Count.EqualTo(1));
        }
    }

    [Test]
    public void EveryVerificationHasItsNameInTheResult()
    {
        var names = Enum.GetValues<SymbolicVerification>().Select(verification => verification.ResultName).ToList();
        Assert.That(names, Is.EqualTo(new[] { "not_possible", "passed", "proved", "failed" }));
    }
}