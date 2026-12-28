using AIStudio.Tools.Mathematics;

using AngouriMath.Core;

using Microsoft.Extensions.Logging.Abstractions;

namespace AIStudio.Tests.Tools.Mathematics;

/// <summary>
/// Checks that the checks of the matrix computations find wrong results. The right ones are in the tests of the computations.
/// </summary>
[TestFixture]
public sealed class MatrixCheckTests
{
    private static readonly MathComputationService SERVICE = new(NullLogger<MathComputationService>.Instance);

    private readonly List<string> issues = [];

    [SetUp]
    public void ForgetTheIssues() => this.issues.Clear();

    private async Task<SymbolicVerification> Check(Func<MatrixWorkspace, SymbolicVerification> check) => await SERVICE.ComputeAsync(token => check(new(Domain.Complex, new(), this.issues, NullLogger.Instance, token)));

    [TestCase("1;2|3;4", "2")]
    [TestCase("a;b|c;d", "a*d + b*c")]
    [TestCase("2;1;0;0;0|1;2;1;0;0|0;1;2;1;0|0;0;1;2;1|0;0;0;1;2", "-6")]
    [TestCase("sqrt(2);1;0;0;0|1;sqrt(2);1;0;0|0;1;sqrt(2);1;0|0;0;1;sqrt(2);1|0;0;0;1;sqrt(2)", "sqrt(2)")]
    [TestCase("x;1;0;0;0|1;x;1;0;0|0;1;x;1;0|0;0;1;x;1|0;0;0;1;x", "x^5 - 4*x^3 + 2*x")]
    [TestCase("i;1;0;0;0|1;i;1;0;0|0;1;i;1;0|0;0;1;i;1|0;0;0;1;i", "0")]
    public async Task FindsAWrongDeterminant(string matrix, string determinant)
    {
        var verification = await this.Check(workspace => workspace.Determinants.IsDeterminant(workspace.Read(MatrixTexts.Read(matrix)), MathExpressionReader.Read(determinant, "determinant")));
        using (Assert.EnterMultipleScope())
        {
            Assert.That(verification, Is.EqualTo(SymbolicVerification.FAILED));
            Assert.That(this.issues, Has.Count.EqualTo(1));
            Assert.That(this.issues[0], Does.StartWith("The result does not hold").Or.Contain("does not"));
        }
    }

    /// <summary>
    /// A determinant which is 0 is not told from a tiny one, so the check of a rank claims nothing about it.
    /// </summary>
    [TestCase("1;2|3;4", SymbolicVerification.PROVED)]
    [TestCase("1;2|2;4", SymbolicVerification.NOT_POSSIBLE)]
    [TestCase("t;1|1;t", SymbolicVerification.PROVED)]
    [TestCase("a;b|2*a;2*b", SymbolicVerification.NOT_POSSIBLE)]
    [TestCase("sqrt(2);1|2;sqrt(2)", SymbolicVerification.NOT_POSSIBLE)]
    [TestCase("sqrt(2);1|2;sqrt(2) + sin(1/10^20)", SymbolicVerification.PASSED)]
    [TestCase("sqrt(2);1|2;sqrt(2) + sin(1/10^80)", SymbolicVerification.PASSED)]
    [TestCase("i;1|1;i", SymbolicVerification.PASSED)]
    public async Task TellsADeterminantFromZero(string matrix, SymbolicVerification expected)
    {
        var verification = await this.Check(workspace => workspace.Determinants.IsOtherThanZero(workspace.Read(MatrixTexts.Read(matrix))));
        Assert.That(verification, Is.EqualTo(expected));
    }

    [Test]
    public async Task FindsAWrongInverse()
    {
        var verification = await this.Check(workspace => workspace.Check.HasProduct(workspace.Read(MatrixTexts.Read("2;1|1;2")), workspace.ReadSecond(MatrixTexts.Read("2/3;-1/3|-1/3;1/3")), "The inverse", MatrixCheck.IdentityAt));
        using (Assert.EnterMultipleScope())
        {
            Assert.That(verification, Is.EqualTo(SymbolicVerification.FAILED));
            Assert.That(this.issues, Has.Count.EqualTo(1));
            Assert.That(this.issues[0], Does.StartWith("The inverse").And.Contain("the entry in row 1, column 2 of the matrix multiplied by it"));
        }
    }

    /// <summary>
    /// The equations are x + y = 1 and x + y = 2, so the first one has to be subtracted from the second one.
    /// </summary>
    [TestCase("-1;1", SymbolicVerification.PROVED, null)]
    [TestCase("1;0", SymbolicVerification.FAILED, "the coefficient of unknown 1 in their weighted sum")]
    [TestCase("1;-1", SymbolicVerification.FAILED, "the right side of their weighted sum")]
    public async Task FindsEquationsWhichDoNotContradictEachOther(string weights, SymbolicVerification expected, string? issue)
    {
        var verification = await this.Check(workspace => workspace.Check.IsContradiction(workspace.Read(MatrixTexts.Read("1;1|1;1")), workspace.ReadVector(MatrixTexts.Read("1;2")[0]), workspace.ReadSecond(MatrixTexts.Read(weights))));
        using (Assert.EnterMultipleScope())
        {
            Assert.That(verification, Is.EqualTo(expected));
            Assert.That(this.issues, issue is null ? Is.Empty : Has.Some.StartsWith("The contradiction between the equations").And.Some.Contain(issue));
        }
    }

    [Test]
    public async Task FindsColumnsWhichAreNoSumsOfThePivotColumns()
    {
        // The third column is twice the second one minus the first one:
        var right = await this.Check(workspace => workspace.Check.SpansTheOthers(workspace.Read(MatrixTexts.Read("1;2;3|4;5;6")), [0, 1], [2], workspace.ReadSecond(MatrixTexts.Read("-1|2"))));
        var wrong = await this.Check(workspace => workspace.Check.SpansTheOthers(workspace.Read(MatrixTexts.Read("1;2;3|4;5;6")), [0, 1], [2], workspace.ReadSecond(MatrixTexts.Read("1|1"))));
        using (Assert.EnterMultipleScope())
        {
            Assert.That(right, Is.EqualTo(SymbolicVerification.PROVED));
            Assert.That(wrong, Is.EqualTo(SymbolicVerification.FAILED), "1 + 2 is 3, but 4 + 5 is not 6.");
            Assert.That(this.issues, Has.Count.EqualTo(1));
            Assert.That(this.issues[0], Does.Contain("the entry in row 2, column 3 of the matrix"));
        }
    }
}