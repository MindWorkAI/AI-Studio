using AIStudio.Tools.Mathematics;

using AngouriMath;
using AngouriMath.Core;

using Microsoft.Extensions.Logging.Abstractions;

namespace AIStudio.Tests.Tools.Mathematics;

/// <summary>
/// Checks systems of equations, ranks, echelon forms, and null spaces, above all where a pivot is 0, tiny, or depends on a variable.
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

    private async Task<LinearAlgebraResult> Solve(string matrix, string rightSide) => await SERVICE.ComputeAsync(token =>
    {
        var read = MatrixTexts.Read(matrix);
        var vector = MatrixTexts.Read(rightSide)[0];
        var doubtfulValues = new DoubtfulValues();
        var realEntryTest = new RealEntryTest(doubtfulValues, NullLogger.Instance, token);
        var domain = read.Append(vector).All(row => row.All(realEntryTest.IsReal)) ? Domain.Real : Domain.Complex;
        return new LinearSystemAlgebra(domain, doubtfulValues, this.issues, NullLogger.Instance, token).Solve(read, vector);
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

    [TestCase("2;3|1;-1", "5;1", "[8/5, 3/5]", SymbolicVerification.PROVED)]
    [TestCase("4", "2", "[1/2]", SymbolicVerification.PROVED)]
    [TestCase("1;0|0;1|1;1", "1;2;3", "[1, 2]", SymbolicVerification.PROVED)]
    [TestCase("0;2|3;0", "a;1", "[1/3, a / 2]", SymbolicVerification.PROVED)]
    [TestCase("1;sqrt(2)|sqrt(2);1", "1;0", "[-1, sqrt(2)]", SymbolicVerification.PASSED)]
    [TestCase("1;i|i;1", "2;0", "[1, -i]", SymbolicVerification.PASSED)]
    [TestCase("cos(t);-sin(t)|sin(t);cos(t)", "1;0", "[cos(t), -sin(t)]", SymbolicVerification.PASSED)]
    public async Task SolvesSystemsWithASingleSolution(string matrix, string rightSide, string expected, SymbolicVerification verification)
    {
        var result = await this.Solve(matrix, rightSide);
        using (Assert.EnterMultipleScope())
        {
            Assert.That(result.Shape, Is.EqualTo(LinearAlgebraShape.VECTOR));
            Assert.That(result.Solutions, Is.EqualTo(SolutionCount.ONE));
            Assert.That(result.FreeParameters, Is.Empty);
            Assert.That(result.Text, Is.EqualTo(expected));
            Assert.That(result.Verification, Is.EqualTo(verification));
            Assert.That(result.Condition, Is.Null);
            Assert.That(this.issues, Is.Empty);
        }
    }

    [TestCase("1;1|2;2", "1;2", "[1 - p_1, p_1]", new[] { "p_1" }, SymbolicVerification.PROVED)]
    [TestCase("1;2;3|4;5;6", "1;1", "[p_1 - 1, 1 - 2 * p_1, p_1]", new[] { "p_1" }, SymbolicVerification.PROVED)]
    [TestCase("0;0|0;0", "0;0", "[p_1, p_2]", new[] { "p_1", "p_2" }, SymbolicVerification.PROVED)]
    [TestCase("0;2;4", "1", "[p_1, (1 - 4 * p_2) / 2, p_2]", new[] { "p_1", "p_2" }, SymbolicVerification.PROVED)]
    [TestCase("1;1|1;1", "a;a", "[a - p_1, p_1]", new[] { "p_1" }, SymbolicVerification.PROVED)]
    [TestCase("1;1|1;1", "p_1;p_1", "[p_1 - q_1, q_1]", new[] { "q_1" }, SymbolicVerification.PROVED)]
    [TestCase("1;1;1", "p_2 + q_1", "[p_2 + q_1 - u_1 - u_2, u_1, u_2]", new[] { "u_1", "u_2" }, SymbolicVerification.PROVED)]
    [TestCase("1;1|1;1", "sin(1)^2 + cos(1)^2;1", null, new[] { "p_1" }, SymbolicVerification.PROVED)]
    public async Task SolvesSystemsWithFreeParameters(string matrix, string rightSide, string? expected, string[] parameters, SymbolicVerification verification)
    {
        var result = await this.Solve(matrix, rightSide);
        using (Assert.EnterMultipleScope())
        {
            Assert.That(result.Solutions, Is.EqualTo(SolutionCount.INFINITELY_MANY));
            Assert.That(result.FreeParameters, Is.EqualTo(parameters));
            Assert.That(result.Text, expected is null ? Is.Not.Null : Is.EqualTo(expected));
            Assert.That(result.Decimals, Is.Empty);
            Assert.That(result.Verification, Is.EqualTo(verification));
            Assert.That(result.Condition, Is.Null);
            Assert.That(this.issues, Is.Empty);
        }
    }

    [TestCase("1;1|1;1", "1;2", null, SymbolicVerification.PROVED)]
    [TestCase("0;0", "1", null, SymbolicVerification.PROVED)]
    [TestCase("1;0|0;1|1;1", "1;2;4", null, SymbolicVerification.PROVED)]
    [TestCase("1;1|1;1", "1;t", "not t - 1 = 0", SymbolicVerification.PROVED)]
    [TestCase("t;t|1;1", "t;2", "not t = 0", SymbolicVerification.PROVED)]
    [TestCase("t;t|t;t", "1;2", null, SymbolicVerification.PROVED)]
    [TestCase("sqrt(2);2|1;sqrt(2)", "1;1", null, SymbolicVerification.PASSED)]
    [TestCase("1;1|1;1", "1;1 + sin(1/10^30)", null, SymbolicVerification.PASSED)]
    public async Task ShowsThatASystemHasNoSolution(string matrix, string rightSide, string? condition, SymbolicVerification verification)
    {
        var result = await this.Solve(matrix, rightSide);
        using (Assert.EnterMultipleScope())
        {
            Assert.That(result.Shape, Is.EqualTo(LinearAlgebraShape.NONE));
            Assert.That(result.Solutions, Is.EqualTo(SolutionCount.NONE));
            Assert.That(result.FreeParameters, Is.Null);
            Assert.That(result.Text, Is.Null);
            Assert.That(result.Decimals, Is.Empty);
            Assert.That(result.Verification, Is.EqualTo(verification));
            Assert.That(result.Condition?.Stringize(), Is.EqualTo(condition));
            Assert.That(this.issues, condition is null ? Is.Empty : Is.EqualTo(new[] { "For values which violate the condition, the system can have solutions." }));
        }
    }

    /// <summary>
    /// The library behind the tool finds no solution of the first system, see AngouriMathMatrixBehaviorTests, and names no condition for the second one.
    /// </summary>
    [Test]
    public async Task SolvesSystemsWithATinyPivotAndWithACondition()
    {
        var tiny = await this.Solve("sqrt(2);1|2;sqrt(2) + sin(1/10^20)", "1;1");
        var condition = await this.Solve("t;1|1;t", "1;1");
        var atOne = await this.Solve("1;1|1;1", "1;1");
        var atMinusOne = await this.Solve("-1;1|1;-1", "1;1");
        using (Assert.EnterMultipleScope())
        {
            Assert.That(tiny.Solutions, Is.EqualTo(SolutionCount.ONE));
            Assert.That(tiny.Verification, Is.EqualTo(SymbolicVerification.PASSED));
            Assert.That(tiny.RoundedDecimals, Is.EqualTo(new[] { "29290000000000000000", "-41420000000000000000" }));
            Assert.That(condition.Text, Is.EqualTo("[1 / (t + 1), 1 / (t + 1)]"));
            Assert.That(condition.Condition?.Stringize(), Is.EqualTo("not (t + 1) * (t - 1) = 0"));
            Assert.That(this.issues, Is.EqualTo(new[] { "For values which violate the condition, the system can have no solution, or further ones." }));
            Assert.That(atOne.Solutions, Is.EqualTo(SolutionCount.INFINITELY_MANY));
            Assert.That(atMinusOne.Solutions, Is.EqualTo(SolutionCount.NONE));
        }
    }

    /// <summary>
    /// The check multiplies the matrix by the solution, so it confirms each of these systems. With many free parameters, it no longer proves it.
    /// </summary>
    [TestCase(20, 20, SymbolicVerification.PROVED)]
    [TestCase(15, 20, SymbolicVerification.PROVED)]
    [TestCase(10, 20, SymbolicVerification.PASSED)]
    [TestCase(20, 5, SymbolicVerification.PROVED)]
    public async Task SolvesSystemsAsLargeAsTheLimits(int equations, int unknowns, SymbolicVerification verification)
    {
        // The right side is the sum of the first column and twice the last one, so there is a solution:
        var random = new Random(equations * unknowns);
        var numbers = Enumerable.Range(0, equations).Select(_ => Enumerable.Range(0, unknowns).Select(_ => random.Next(-9, 10)).ToArray()).ToArray();
        var result = await this.Solve(MatrixTexts.OfIntegers(equations, unknowns, (row, column) => numbers[row][column]), string.Join(';', numbers.Select(row => row[0] + 2 * row[^1])));
        using (Assert.EnterMultipleScope())
        {
            Assert.That(result.Entries, Has.Count.EqualTo(unknowns));
            Assert.That(result.Solutions, Is.EqualTo(equations < unknowns ? SolutionCount.INFINITELY_MANY : SolutionCount.ONE));
            Assert.That(result.FreeParameters, Has.Count.EqualTo(Math.Max(unknowns - equations, 0)));
            Assert.That(result.FreeParameters, Has.None.StartsWith("t").And.None.StartsWith("r"), "Stored results are called r1, and tables t1.");
            Assert.That(result.Verification, Is.EqualTo(verification));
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