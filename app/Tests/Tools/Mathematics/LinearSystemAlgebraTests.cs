using AIStudio.Tools.Mathematics;

using AngouriMath;
using AngouriMath.Core;

using Microsoft.Extensions.Logging.Abstractions;

namespace AIStudio.Tests.Tools.Mathematics;

/// <summary>
/// Checks ranks, echelon forms, and null spaces, above all where a pivot is 0, tiny, or depends on a variable.
/// </summary>
[TestFixture]
public sealed class LinearSystemAlgebraTests
{
    private static readonly MathComputationService SERVICE = new(NullLogger<MathComputationService>.Instance);

    private readonly List<string> issues = [];

    [SetUp]
    public void ForgetTheIssues() => this.issues.Clear();

    private async Task<LinearAlgebraResult> Compute(Func<LinearSystemAlgebra, IReadOnlyList<IReadOnlyList<Entity>>, LinearAlgebraResult> compute, string matrix) => await SERVICE.ComputeAsync(token =>
    {
        var read = MatrixTexts.Read(matrix);
        var doubtfulValues = new DoubtfulValues();
        var realEntryTest = new RealEntryTest(doubtfulValues, NullLogger.Instance, token);
        var domain = read.All(row => row.All(realEntryTest.IsReal)) ? Domain.Real : Domain.Complex;
        return compute(new(domain, doubtfulValues, this.issues, NullLogger.Instance, token), read);
    });

    [TestCase("1;2|3;4", "2", SymbolicVerification.PROVED)]
    [TestCase("1;2|2;4", "1", SymbolicVerification.PROVED)]
    [TestCase("0;0;0|0;0;0", "0", SymbolicVerification.PROVED)]
    [TestCase("0;0;1|0;0;2", "1", SymbolicVerification.PROVED)]
    [TestCase("1;2;3|4;5;6|7;8;9", "2", SymbolicVerification.PROVED)]
    [TestCase("1;2;3;4", "1", SymbolicVerification.PROVED)]
    [TestCase("1/10^20;1|1;10^20", "1", SymbolicVerification.PROVED)]
    [TestCase("sqrt(2);2|1;sqrt(2)", "1", SymbolicVerification.PASSED)]
    [TestCase("sqrt(2);1|2;sqrt(2) + sin(1/10^20)", "2", SymbolicVerification.PASSED)]
    [TestCase("i*sqrt(2);1|-2;i*sqrt(2)", "1", SymbolicVerification.PASSED)]
    [TestCase("1;1+i/10^30|1;1", "2", SymbolicVerification.PASSED)]
    public async Task FindsTheRank(string matrix, string expected, SymbolicVerification verification)
    {
        var result = await this.Compute((algebra, rows) => algebra.Rank(rows), matrix);
        using (Assert.EnterMultipleScope())
        {
            Assert.That(result.Shape, Is.EqualTo(LinearAlgebraShape.NUMBER));
            Assert.That(result.Text, Is.EqualTo(expected));
            Assert.That(result.Decimals, Is.EqualTo(new[] { expected }));
            Assert.That(result.Verification, Is.EqualTo(verification));
            Assert.That(result.Condition, Is.Null);
            Assert.That(this.issues, Is.Empty);
        }
    }

    [TestCase("t;1|1;t", "2", "not (t + 1) * (t - 1) = 0")]
    [TestCase("t;1", "1", null)]
    [TestCase("a;b|2*a;2*b", "1", "not a = 0")]
    [TestCase("cos(t);-sin(t)|sin(t);cos(t)", "2", null)]
    public async Task NamesTheConditionOfARank(string matrix, string expected, string? condition)
    {
        var result = await this.Compute((algebra, rows) => algebra.Rank(rows), matrix);
        using (Assert.EnterMultipleScope())
        {
            Assert.That(result.Text, Is.EqualTo(expected));
            Assert.That(result.Condition?.Stringize(), Is.EqualTo(condition));
            Assert.That(this.issues, condition is null ? Is.Empty : Is.EqualTo(new[] { "For values which violate the condition, the rank can be smaller." }));
        }
    }

    [TestCase("1;2;3|4;5;6", "[[1, 0, -1], [0, 1, 2]]", new[] { 1, 2 })]
    [TestCase("0;2;4|0;1;2|0;0;0", "[[0, 1, 2], [0, 0, 0], [0, 0, 0]]", new[] { 2 })]
    [TestCase("0;0|0;0", "[[0, 0], [0, 0]]", new int[0])]
    [TestCase("1;sqrt(2);0|sqrt(2);2;1", "[[1, sqrt(2), 0], [0, 0, 1]]", new[] { 1, 3 })]
    [TestCase("2;4|3;5", "[[1, 0], [0, 1]]", new[] { 1, 2 })]
    public async Task FindsTheEchelonForm(string matrix, string expected, int[] pivotColumns)
    {
        var result = await this.Compute((algebra, rows) => algebra.EchelonForm(rows), matrix);
        using (Assert.EnterMultipleScope())
        {
            Assert.That(result.Text, Is.EqualTo(expected));
            Assert.That(result.PivotColumns, Is.EqualTo(pivotColumns));
            Assert.That(result.Verification, Is.EqualTo(matrix.Contains("sqrt", StringComparison.Ordinal) ? SymbolicVerification.PASSED : SymbolicVerification.PROVED));
            Assert.That(result.Condition, Is.Null);
            Assert.That(this.issues, Is.Empty);
        }
    }

    [Test]
    public async Task NamesTheConditionOfAnEchelonForm()
    {
        var single = await this.Compute((algebra, rows) => algebra.EchelonForm(rows), "t;1");
        var square = await this.Compute((algebra, rows) => algebra.EchelonForm(rows), "t;1|1;t");
        using (Assert.EnterMultipleScope())
        {
            Assert.That(single.Text, Is.EqualTo("[[1, 1 / t]]"));
            Assert.That(single.Condition?.Stringize(), Is.EqualTo("not t = 0"));
            Assert.That(square.Text, Is.EqualTo("[[1, 0], [0, 1]]"));
            Assert.That(square.Condition?.Stringize(), Is.EqualTo("not (t + 1) * (t - 1) = 0"));
            Assert.That(this.issues, Has.All.EqualTo("For values which violate the condition, the echelon form can be another one."));
        }
    }

    [TestCase("1;2;3|4;5;6", 1, "[[1], [-2], [1]]")]
    [TestCase("1;2|2;4", 1, "[[-2], [1]]")]
    [TestCase("0;0|0;0", 2, "[[1, 0], [0, 1]]")]
    [TestCase("1;1;1", 2, "[[-1, -1], [1, 0], [0, 1]]")]
    [TestCase("1;2|3;4", 0, null)]
    [TestCase("(1-sqrt(5))/2;1|1;(-1-sqrt(5))/2", 1, "[[(1 + sqrt(5)) / 2], [1]]")]
    public async Task FindsTheNullSpace(string matrix, int dimension, string? expected)
    {
        var result = await this.Compute((algebra, rows) => algebra.NullSpace(rows), matrix);
        using (Assert.EnterMultipleScope())
        {
            Assert.That(result.Dimension, Is.EqualTo(dimension));
            Assert.That(result.Text, Is.EqualTo(expected));
            Assert.That(result.Latex, expected is null ? Is.Null : Is.Not.Null);
            Assert.That(result.Shape, Is.EqualTo(dimension == 0 ? LinearAlgebraShape.NONE : LinearAlgebraShape.MATRIX));
            Assert.That(result.Verification, Is.EqualTo(matrix.Contains("sqrt", StringComparison.Ordinal) ? SymbolicVerification.PASSED : SymbolicVerification.PROVED));
            Assert.That(this.issues, Is.Empty);
        }
    }

    [Test]
    public async Task NamesTheConditionOfAnEmptyNullSpace()
    {
        var result = await this.Compute((algebra, rows) => algebra.NullSpace(rows), "t;1|1;t");
        using (Assert.EnterMultipleScope())
        {
            Assert.That(result.Dimension, Is.Zero);
            Assert.That(result.Condition?.Stringize(), Is.EqualTo("not (t + 1) * (t - 1) = 0"));
            Assert.That(this.issues, Is.EqualTo(new[] { "For values which violate the condition, the null space can be larger." }));
        }
    }
}