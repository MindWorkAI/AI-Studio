using AIStudio.Tools.Mathematics;

using AngouriMath;

using Microsoft.Extensions.Logging.Abstractions;

namespace AIStudio.Tests.Tools.Mathematics;

/// <summary>
/// Records how AngouriMath computes with matrices, which is why MatrixElimination does so instead.
/// </summary>
/// <remarks>
/// When one of these tests fails after an update, AngouriMath may have got better at it. Then check whether the tools still need
/// their own way.
/// </remarks>
[TestFixture]
public sealed class AngouriMathMatrixBehaviorTests
{
    private const string TINY_PIVOT = "sqrt(2), 1; 2, sqrt(2) + sin(1/10^20)";

    private static readonly MathComputationService SERVICE = new(NullLogger<MathComputationService>.Instance);

    private static Entity.Matrix Matrix(string text)
    {
        var rows = text.Split(';').Select(row => row.Split(',').Select(entry => MathExpressionReader.Read(entry, "matrix")).ToArray()).ToArray();
        var entries = new Entity[rows.Length, rows[0].Length];
        for (var row = 0; row < rows.Length; row++)
            for (var column = 0; column < rows[0].Length; column++)
                entries[row, column] = rows[row][column];

        return MathS.Matrix(entries);
    }

    private static async Task<string?> Text(string matrix, Func<Entity.Matrix, object?> compute) => await SERVICE.ComputeAsync(_ => compute(Matrix(matrix))?.ToString());

    [Test]
    public async Task TakesATinyPivotForZero()
    {
        using (Assert.EnterMultipleScope())
        {
            Assert.That(await Text(TINY_PIVOT, matrix => matrix.Rank), Is.EqualTo("1"), "The rank is 2.");
            Assert.That(async () => await Text(TINY_PIVOT, matrix => matrix.Inverse), Throws.InstanceOf<InvalidCastException>());
        }
    }

    [Test]
    public async Task NamesNoConditionForAnEchelonFormWithVariables()
    {
        using (Assert.EnterMultipleScope())
        {
            Assert.That(await Text("t, 1; 1, t", matrix => matrix.ReducedRowEchelonForm), Is.EqualTo("[[1, 0], [0, 1]]"), "For t = 1 and t = -1, it is another one.");
            Assert.That(await Text("t, 1; 1, t", matrix => matrix.Rank), Is.EqualTo("2"));
        }
    }

    [Test]
    public async Task GivesNoReasonWhenThereIsNoResult()
    {
        using (Assert.EnterMultipleScope())
        {
            Assert.That(await Text("1, 2, 3; 4, 5, 6", matrix => matrix.Determinant), Is.Null);
            Assert.That(await Text("1, 2, 3; 4, 5, 6", matrix => matrix.Inverse), Is.Null);
            Assert.That(await Text("1, 2; 2, 4", matrix => matrix.Inverse), Is.Null);
        }
    }

    /// <summary>
    /// Counts the nodes of the inverse of a matrix whose entries are a + b*sqrt(2).
    /// </summary>
    /// <remarks>
    /// With 5 rows, it has 95,000 of them; with 10 rows, the computation neither ends nor stops when it is cancelled.
    /// </remarks>
    [TestCase("2 + 4*sqrt(2), 3 + sqrt(2); 4 + 5*sqrt(2), 6 + 2*sqrt(2)", 100)]
    [TestCase("2 + 4*sqrt(2), 3 + sqrt(2), 4 + 3*sqrt(2); 4 + 5*sqrt(2), 6 + 2*sqrt(2), 8 + 4*sqrt(2); 3 + sqrt(2), 6 + 3*sqrt(2), 9 + 5*sqrt(2)", 1_000)]
    [TestCase("2 + 4*sqrt(2), 3 + sqrt(2), 4 + 3*sqrt(2), 5 + 5*sqrt(2); 4 + 5*sqrt(2), 6 + 2*sqrt(2), 8 + 4*sqrt(2), 10 + sqrt(2); 3 + sqrt(2), 6 + 3*sqrt(2), 9 + 5*sqrt(2), 12 + 2*sqrt(2); 5 + 2*sqrt(2), 9 + 4*sqrt(2), 13 + sqrt(2), 17 + 3*sqrt(2)", 10_000)]
    public async Task InversesWithRootsGrowTenfoldWithEachRow(string text, int minNodes) => Assert.That(await SERVICE.ComputeAsync(_ => Matrix(text).Inverse!.Nodes.Count()), Is.GreaterThan(minNodes));

    [Test]
    public async Task GivesTheSameAnswerForNoSolutionAndForATinyPivot()
    {
        var solutions = await SERVICE.ComputeAsync(_ => new[] { "x + y = 1; x + y = 2", "sqrt(2)*x + y = 1; 2*x + (sqrt(2) + sin(1/10^20))*y = 1", "2*x + 3*y = 5; x - y = 1" }
            .Select(system => system.Split(';').Select(equation => MathExpressionReader.Read(equation, "system")).Aggregate((first, second) => first & second))
            .Select(system => MathS.SolveSystemWithParameters(system, MathS.Var("x"), MathS.Var("y")) is null)
            .ToArray());
        Assert.That(solutions, Is.EqualTo(new[] { true, true, false }), "The second system has a solution.");
    }

    /// <summary>
    /// Records why EquationSystemSolver solves systems of equations on its own.
    /// </summary>
    /// <param name="text">The equations.</param>
    /// <param name="expected">What AngouriMath returns for x and y.</param>
    /// <param name="truth">What it should say.</param>
    [TestCase("(x - 1)*(sin(x) + y - 1) = 0; x + y = 1", "[[1, 0]]", "(0, 1) is a solution as well.")]
    [TestCase("e^x = y; x + y = 1", null, "(0, 1) is a solution.")]
    [TestCase("x + y = 1; x + y = 2", null, "Here, there really is none.")]
    [TestCase("a*x + y = 1; y = 0", "[[1 / a, -(a * 1 / a + -1)]]", "It names no condition, although there is no solution for a = 0.")]
    public async Task LosesSolutionsOfASystemWithoutAWord(string text, string? expected, string truth) => Assert.That(
        await SERVICE.ComputeAsync(_ => MathS.SolveSystemWithParameters(text.Split(';').Select(equation => MathExpressionReader.Read(equation, "system")).Aggregate((first, second) => first & second), MathS.Var("x"), MathS.Var("y"))?.Rows.ToString()),
        Is.EqualTo(expected), truth);

    [Test]
    public async Task EigenvaluesHaveNoMultiplicity()
    {
        using (Assert.EnterMultipleScope())
        {
            Assert.That(await Text("1, 1; 0, 1", matrix => matrix.Eigenvalues), Is.EqualTo("{ 1 }"), "It is a double one with a single eigenvector.");
            Assert.That(await Text(TINY_PIVOT, matrix => matrix.Eigenvalues), Is.EqualTo("{ 0, -(-2) * sqrt(2) }"), "The determinant is not 0, so neither is any eigenvalue.");
        }
    }

    [Test]
    public async Task WritesAMatrixWithOneColumnLikeAVector()
    {
        using (Assert.EnterMultipleScope())
        {
            Assert.That(await Text("1; 2", matrix => matrix), Is.EqualTo("[1, 2]"));
            Assert.That(await Text("5", matrix => matrix), Is.EqualTo("[5]"));
            Assert.That(await Text("1, 2", matrix => matrix), Is.EqualTo("[[1, 2]]"));
        }
    }
}