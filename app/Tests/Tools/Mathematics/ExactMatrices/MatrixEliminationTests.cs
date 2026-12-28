using AIStudio.Tools.Mathematics;
using AIStudio.Tools.Mathematics.ExactMatrices;

using AngouriMath;
using AngouriMath.Core;

using Microsoft.Extensions.Logging.Abstractions;

namespace AIStudio.Tests.Tools.Mathematics.ExactMatrices;

/// <summary>
/// Checks the elimination of matrices with numbers, roots, and variables: against AngouriMath where it can compute, and
/// against the definition of an inverse everywhere else.
/// </summary>
[TestFixture]
public sealed class MatrixEliminationTests
{
    private static readonly MathComputationService SERVICE = new(NullLogger<MathComputationService>.Instance);

    private static async Task<T> With<T>(Func<ExactArithmetic, T> compute) => await SERVICE.ComputeAsync(token => compute(new(Domain.Complex, new(), NullLogger.Instance, token)));

    private static ExactMatrix Read(ExactArithmetic arithmetic, string text)
    {
        var rows = text.Split(';').Select(row => row.Split(',').Select(entry => arithmetic.Reader.Read(VectorEntryReader.Read(entry, "matrix"))).ToArray()).ToArray();
        return ExactMatrix.Of(rows.Length, rows[0].Length, (row, column) => rows[row][column]);
    }

    /// <summary>
    /// A matrix whose entries look random, but are the same in every run.
    /// </summary>
    private static string Matrix(int rows, int columns, int seed, Func<Random, string> entry)
    {
        var random = new Random(seed);
        return string.Join(';', Enumerable.Range(0, rows).Select(_ => string.Join(',', Enumerable.Range(0, columns).Select(_ => entry(random)))));
    }

    private static string Entry(string kind, Random random) => kind switch
    {
        "integer" => $"{random.Next(-9, 10)}",
        "fraction" => $"{random.Next(-9, 10)}/{random.Next(1, 10)}",
        "root" => $"{random.Next(-9, 10)} + {random.Next(-9, 10)}*sqrt(2)",
        "roots" => $"{random.Next(-3, 4)}*sqrt({random.Next(2, 8)})/{random.Next(1, 4)}",
        "complex" => $"{random.Next(-9, 10)} + {random.Next(-9, 10)}*i",
        "pi" => $"{random.Next(-9, 10)}*pi + {random.Next(-9, 10)}",
        "variable" => $"{random.Next(-2, 3)}*t + {random.Next(-9, 10)}",
        "variables" => $"{random.Next(1, 9)}*{(char)('a' + random.Next(0, 4))}",
        _ => $"{random.Next(1, 9)}/({(char)('a' + random.Next(0, 2))} + {random.Next(1, 4)})",
    };

    /// <summary>
    /// The inverse of a matrix, straight from its reduced form.
    /// </summary>
    private static ExactMatrix InverseOf(ExactArithmetic arithmetic, ExactMatrix matrix)
    {
        var size = matrix.RowCount;
        var reduced = new MatrixElimination(arithmetic).Reduce(matrix.With(ExactMatrix.Identity(size)), size);
        Assert.That(reduced.Rank, Is.EqualTo(size));
        return ExactMatrix.Of(size, size, (row, column) => arithmetic.Fractions.Of(reduced.Numerators[row][size + column], reduced.Denominator));
    }

    private static ExactMatrix Product(ExactArithmetic arithmetic, ExactMatrix first, ExactMatrix second) => ExactMatrix.Of(first.RowCount, second.ColumnCount, (row, column) => Enumerable.Range(0, first.ColumnCount)
        .Select(index => arithmetic.Fractions.Multiply(first[row, index], second[index, column]))
        .Aggregate(arithmetic.Fractions.Add));

    /// <summary>
    /// The rows are swapped to reach a pivot, and nobody but PivotRows remembers where they came from.
    /// </summary>
    [Test]
    public async Task RemembersTheRowsOfThePivots()
    {
        var reduced = await With(arithmetic => new MatrixElimination(arithmetic).Reduce(Read(arithmetic, "0,0,5;0,2,1;3,1,1;6,2,2"), 3));
        using (Assert.EnterMultipleScope())
        {
            Assert.That(reduced.PivotRows, Is.EqualTo(new[] { 2, 1, 0 }));
            Assert.That(reduced.PivotColumns, Is.EqualTo(new[] { 0, 1, 2 }));
        }
    }

    [Test]
    public async Task DividesAReducedMatrixByItsDenominator()
    {
        // The last column is the right side of a system, which takes no part in the search for pivots:
        var entries = await With(arithmetic =>
        {
            var elimination = new MatrixElimination(arithmetic);
            var reduced = elimination.Reduce(Read(arithmetic, "2,3,1,5;1,-1,1,1"), 3);
            return elimination.Divide(reduced, ExactFraction.Of(reduced.Denominator), 3).Entries.Select(entry => arithmetic.Writer.Write(entry).Stringize()).ToArray();
        });

        Assert.That(entries, Is.EqualTo(new[] { "1", "0", "4/5", "8/5", "0", "1", "-1/5", "3/5" }));
    }

    [Test]
    public async Task InvertsMatricesOfEveryKind([Values("integer", "fraction", "root", "roots", "complex", "pi", "variable", "variables", "denominator")] string kind, [Values(1, 2, 3, 4)] int size)
    {
        var text = Matrix(size, size, size, random => Entry(kind, random));
        var product = await With(arithmetic =>
        {
            var matrix = Read(arithmetic, text);
            return Product(arithmetic, matrix, InverseOf(arithmetic, matrix)).Entries.Select(entry => arithmetic.Writer.Write(arithmetic.Cancellation.Cancel(entry)).ToString()).ToArray();
        });

        Assert.That(product, Is.EqualTo(Enumerable.Range(0, size * size).Select(index => index % (size + 1) == 0 ? "1" : "0")), text);
    }

    [Test]
    public async Task GivesTheSameDeterminantAsTheLibrary([Values("integer", "fraction", "root", "roots", "variable", "variables")] string kind, [Values(1, 2, 3, 4)] int size)
    {
        var text = Matrix(size, size, 10 + size, random => Entry(kind, random));
        var isSame = await With(arithmetic =>
        {
            var entries = new Entity[size, size];
            var rows = text.Split(';').Select(row => row.Split(',')).ToArray();
            for (var row = 0; row < size; row++)
                for (var column = 0; column < size; column++)
                    entries[row, column] = VectorEntryReader.Read(rows[row][column], "matrix");

            var difference = arithmetic.Fractions.Subtract(new MatrixElimination(arithmetic).DeterminantOf(Read(arithmetic, text)), arithmetic.Reader.Read(MathS.Matrix(entries).Determinant!));
            return difference.IsZero;
        });

        Assert.That(isSame, Is.True, text);
    }

    [TestCase("1, 2; 2, 4", 1)]
    [TestCase("0, 0; 0, 0", 0)]
    [TestCase("0", 0)]
    [TestCase("5", 1)]
    [TestCase("1, 2, 3; 4, 5, 6", 2)]
    [TestCase("1, 2; 2, 4; 3, 6", 1)]
    [TestCase("0, 1, 2; 0, 2, 4; 0, 0, 1", 2)]
    [TestCase("1, 2, 3; 4, 5, 6; 7, 8, 9", 2)]
    [TestCase("sqrt(2), 1; 2, sqrt(2)", 1)]
    [TestCase("sqrt(2), 1; 2, sqrt(2) + 1/10^20", 2)]
    [TestCase("sqrt(2), 1; 2, sqrt(2) + sin(1/10^20)", 2)]
    [TestCase("0, i*sqrt(2); i/10^30, 0", 2)]
    [TestCase("cos(pi/3), -sin(pi/3); sin(pi/3), cos(pi/3)", 2)]
    [TestCase("i, 1; -1, i", 1)]
    [TestCase("sin(1)^2 + cos(1)^2 - 1, 0; 0, 1", 1)]
    [TestCase("sin(1)^2 + cos(1)^2 - 1, 2; 3, 4", 2)]
    [TestCase("sin(1)^2 + cos(1)^2, 1, 2; 1, 1, 3; 2, 2, 7", 2)]
    [TestCase("sin(t)^2 + cos(t)^2, 1; 1, 1", 1)]
    [TestCase("t, 1; 1, t", 2)]
    [TestCase("t, t^2; 1, t", 1)]
    [TestCase("sqrt(t^2), 1; t, 1", 2)]
    public async Task FindsTheRank(string text, int rank)
    {
        var ranks = await With(arithmetic =>
        {
            var matrix = Read(arithmetic, text);
            var elimination = new MatrixElimination(arithmetic);
            return new[] { elimination.FindRank(matrix).Rank, elimination.Reduce(matrix, matrix.ColumnCount).Rank, elimination.FindRank(matrix.Transposed()).Rank };
        });

        Assert.That(ranks, Is.All.EqualTo(rank));
    }

    [TestCase("t, 1", "1", "t")]
    [TestCase("t, 1; 1, t", "1 - t ^ 2", "1 - t ^ 2")]
    [TestCase("t, 2; 0, 3; 1, 1", "3", "3")]
    public async Task PrefersPivotsWithoutVariables(string text, string pivotOfRank, string pivotOfReducedForm)
    {
        var pivots = await With(arithmetic =>
        {
            var matrix = Read(arithmetic, text);
            var elimination = new MatrixElimination(arithmetic);
            return new[] { elimination.FindRank(matrix), elimination.Reduce(matrix, matrix.ColumnCount) }.Select(reduced => arithmetic.Writer.Write(reduced.Denominator).ToString()).ToArray();
        });

        Assert.That(pivots, Is.EqualTo(new[] { pivotOfRank, pivotOfReducedForm }));
    }

    [TestCase("1, 2, 3; 2, 4, 7", "1 2 0 | 0 0 1", new[] { 0, 2 })]
    [TestCase("0, 2, 4; 1, 1, 1", "1 0 -1 | 0 1 2", new[] { 0, 1 })]
    [TestCase("1/2, 1/3; 1/4, 1/5; 1, 1", "1 0 | 0 1 | 0 0", new[] { 0, 1 })]
    [TestCase("sqrt(2), 1; 2, sqrt(2)", "1 sqrt(2) / 2 | 0 0", new[] { 0 })]
    [TestCase("t, 1", "1 1 / t", new[] { 0 })]
    [TestCase("0, 0", "0 0", new int[0])]
    public async Task ReducesAMatrix(string text, string expected, int[] pivotColumns)
    {
        var (form, columns) = await With(arithmetic =>
        {
            var matrix = Read(arithmetic, text);
            var reduced = new MatrixElimination(arithmetic).Reduce(matrix, matrix.ColumnCount);
            return KeyValuePair.Create(string.Join(" | ", reduced.Numerators.Select(row => string.Join(' ', row.Select(entry => arithmetic.Writer.Write(arithmetic.Fractions.Of(entry, reduced.Denominator)).ToString())))), reduced.PivotColumns);
        });

        using (Assert.EnterMultipleScope())
        {
            Assert.That(form, Is.EqualTo(expected));
            Assert.That(columns, Is.EqualTo(pivotColumns));
        }
    }

    [TestCase(4)]
    [TestCase(8)]
    public async Task AFourierMatrixTimesItsConjugateIsAMultipleOfTheIdentity(int size)
    {
        var entries = await With(arithmetic =>
        {
            var matrix = ExactMatrix.Of(size, size, (row, column) => arithmetic.Reader.Read(VectorEntryReader.Read($"e^(-2*pi*i*{row * column}/{size})", "matrix")));
            var conjugate = ExactMatrix.Of(size, size, (row, column) => arithmetic.Reader.Read(VectorEntryReader.Read($"e^(2*pi*i*{row * column}/{size})", "matrix")));
            var inverse = InverseOf(arithmetic, matrix);
            return Product(arithmetic, matrix, conjugate).Entries.Concat(inverse.Entries.Zip(conjugate.Entries, (first, second) => arithmetic.Fractions.Subtract(arithmetic.Fractions.Multiply(first, ExactFraction.Of(size)), second))).Select(entry => (int)entry.Numerator.Integer!.Value).ToArray();
        });

        Assert.That(entries, Is.EqualTo(Enumerable.Range(0, 2 * size * size).Select(index => index < size * size && index % (size + 1) == 0 ? size : 0)));
    }

    [TestCase("1, 2; 3, 4", true)]
    [TestCase("pi, 2; 3, 4", true)]
    [TestCase("sin(1), 2; 3, 4", false)]
    [TestCase("e^(ln(2)), 2; 3, 4", false)]
    public async Task KnowsWhetherItRestsOnDigits(string text, bool isCertain)
    {
        var answer = await With(arithmetic =>
        {
            new MatrixElimination(arithmetic).DeterminantOf(Read(arithmetic, text));
            return arithmetic.IsCertain;
        });

        Assert.That(answer, Is.EqualTo(isCertain));
    }

    /// <summary>
    /// The digits of all rows add up. The row with 1 and a number with 250 digits has a length with as many.
    /// </summary>
    [TestCase(249, true)]
    [TestCase(251, false)]
    public async Task RefusesResultsWithTooManyDigitsBeforeComputingThem(int exponent, bool isComputed)
    {
        var text = string.Join(';', Enumerable.Range(0, 20).Select(row => string.Join(',', Enumerable.Range(0, 20).Select(column => row == column ? $"10^{exponent}" : "0"))));
        var determinant = With(arithmetic => new MatrixElimination(arithmetic).DeterminantOf(Read(arithmetic, text)).Numerator.Integer!.Value.ToString());
        if (isComputed)
            Assert.That(await determinant, Has.Length.EqualTo(20 * exponent + 1));
        else
            Assert.That(async () => await determinant, Throws.TypeOf<MathComputationException>().With.Message.EqualTo("The exact result may contain numbers with about 5,020 digits, but at most 5,000 are computed with matrices. The digits of all rows add up."));
    }

    [Test]
    public async Task RefusesWhatNeedsTooManySteps()
    {
        var inverse = With(arithmetic => InverseOf(arithmetic, ExactMatrix.Of(6, 6, (row, column) => ExactFraction.Of(arithmetic.Ring.UnknownFor(MathS.Var($"a_{6 * row + column + 1}"))))));
        Assert.That(async () => await inverse, Throws.TypeOf<MathComputationException>().With.Message.StartsWith("The exact result needs more than 1,000,000 products of single terms, which is the limit of the tool."));
    }
}