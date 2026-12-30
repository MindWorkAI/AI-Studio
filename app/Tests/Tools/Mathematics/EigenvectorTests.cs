using System.Globalization;
using System.Numerics;

using AIStudio.Tools.Mathematics;

using AngouriMath.Core;

using Microsoft.Extensions.Logging.Abstractions;

namespace AIStudio.Tests.Tools.Mathematics;

/// <summary>
/// Checks the eigenvectors of a matrix: as many as there are, short and exact, with the condition they need, and how far they were checked.
/// </summary>
[TestFixture]
public sealed class EigenvectorTests
{
    private const string CAN_COINCIDE = "For some values of the variables, different eigenvalues can become the same one. Its multiplicity is then the sum of theirs, but neither its eigenvectors nor whether the matrix is diagonalizable follow from this result.";

    private const string VIOLATES_CONDITION = "For values which violate the condition, an eigenvector can be 0, or there can be further ones.";

    private const string HAS_VARIABLES = "Eigenvalue 1: the polynomial has variables, so there are neither values nor decimals for its roots.";

    private static readonly MathComputationService SERVICE = new(NullLogger<MathComputationService>.Instance);

    private readonly List<string> issues = [];

    [SetUp]
    public void ForgetTheIssues() => this.issues.Clear();

    private async Task<LinearAlgebraResult> EigenvectorsOf(string matrix) => await SERVICE.ComputeAsync(token =>
    {
        var rows = MatrixTexts.Read(matrix);
        var doubtfulValues = new DoubtfulValues();
        var realEntryTest = new RealEntryTest(doubtfulValues, NullLogger.Instance, token);
        var domain = rows.All(row => row.All(realEntryTest.IsReal)) ? Domain.Real : Domain.Complex;
        return new EigenAlgebra(domain, doubtfulValues, this.issues, NullLogger.Instance, token).Eigenvectors(rows);
    });

    /// <summary>
    /// One text for all eigenvalues: each with its eigenvectors after a colon.
    /// </summary>
    private static string Show(LinearAlgebraResult result) => string.Join(" | ", result.Eigenvalues!.Select(eigenvalue =>
        $"{(eigenvalue.IsRootOf ? "root of " : string.Empty)}{eigenvalue.Text} : {string.Join(" ", eigenvalue.Vectors!.Select(vector => $"[{string.Join(", ", vector.Entries)}]"))}"));

    [TestCase("5", "5 : [1]", true, SymbolicVerification.PROVED)]
    [TestCase("2;1|1;2", "1 : [-1, 1] | 3 : [1, 1]", true, SymbolicVerification.PROVED)]
    [TestCase("1;1|0;1", "1 : [1, 0]", false, SymbolicVerification.PROVED)]
    [TestCase("1;0|0;1", "1 : [1, 0] [0, 1]", true, SymbolicVerification.PROVED)]
    [TestCase("0;1;0|0;0;1|0;0;0", "0 : [1, 0, 0]", false, SymbolicVerification.PROVED)]
    [TestCase("2;1;0|0;2;0|0;0;2", "2 : [1, 0, 0] [0, 0, 1]", false, SymbolicVerification.PROVED)]
    [TestCase("1;2|3;4", "(5 - sqrt(33)) / 2 : [4, 3 - sqrt(33)] | (5 + sqrt(33)) / 2 : [4, 3 + sqrt(33)]", true, SymbolicVerification.PROVED)]
    [TestCase("1/2;1/3|1/4;1/5", "(21 - sqrt(381)) / 60 : [9 - sqrt(381), 15] | (21 + sqrt(381)) / 60 : [9 + sqrt(381), 15]", true, SymbolicVerification.PROVED)]
    [TestCase("0;1|-1;0", "-i : [i, 1] | i : [-i, 1]", true, SymbolicVerification.PROVED)]
    [TestCase("0;-i|i;0", "-1 : [1, -i] | 1 : [1, i]", true, SymbolicVerification.PASSED)]
    [TestCase("1;1;1;1|1;-i;-1;i|1;-1;1;-1|1;i;-1;-i", "-2 : [-1, 1, 1, 1] | -2 * i : [0, -1, 0, 1] | 2 : [1, 0, 1, 0] [2, 1, 0, 1]", true, SymbolicVerification.PASSED)]
    [TestCase("sqrt(2);1|1;0", "(sqrt(2) - sqrt(6)) / 2 : [sqrt(2) - sqrt(6), 2] | (sqrt(2) + sqrt(6)) / 2 : [sqrt(2) + sqrt(6), 2]", true, SymbolicVerification.PROVED)]
    [TestCase("2;1;0;0|1;1;0;0|0;0;2;1|0;0;1;1", "(3 - sqrt(5)) / 2 : [1 - sqrt(5), 2, 0, 0] [0, 0, 1 - sqrt(5), 2] | (3 + sqrt(5)) / 2 : [1 + sqrt(5), 2, 0, 0] [0, 0, 1 + sqrt(5), 2]", true, SymbolicVerification.PROVED)]
    [TestCase("1;a|0;2", "1 : [1, 0] | 2 : [a, 1]", true, SymbolicVerification.PROVED)]
    [TestCase("a;1|0;a", "a : [1, 0]", false, SymbolicVerification.PROVED)]
    public async Task FindsEigenvectors(string matrix, string expected, bool isDiagonalizable, SymbolicVerification verification)
    {
        var result = await this.EigenvectorsOf(matrix);
        using (Assert.EnterMultipleScope())
        {
            Assert.That(Show(result), Is.EqualTo(expected));
            Assert.That(result.IsDiagonalizable, Is.EqualTo(isDiagonalizable));
            Assert.That(result.IsComplete, Is.True);
            Assert.That(result.Digits, Is.EqualTo(15));
            Assert.That(result.Condition, Is.Null);
            Assert.That(result.Verification, Is.EqualTo(verification));
            Assert.That(this.issues, Is.Empty);
        }
    }

    /// <remarks>
    /// With a root in place of x, the entries are an eigenvector which belongs to this root. In the matrices with six rows, each root
    /// occurs twice: the first has two eigenvectors for it, and the second only one.
    /// </remarks>
    [TestCase("1;2;3|4;5;6|7;8;10", "x ^ 3 - 16 * x ^ 2 - 12 * x + 3 : [x ^ 2 - 15 * x + 2, 4 * x + 2, 7 * x - 3]", 1, true, SymbolicVerification.PROVED)]
    [TestCase("0;0;0;-1|1;0;0;0|0;1;0;0|0;0;1;0", "x ^ 4 + 1 : [x ^ 3, x ^ 2, x, 1]", 1, true, SymbolicVerification.PROVED)]
    [TestCase("0;0;2;0;0;0|1;0;0;0;0;0|0;1;0;0;0;0|0;0;0;0;0;2|0;0;0;1;0;0|0;0;0;0;1;0", "x ^ 3 - 2 : [x ^ 2, x, 1, 0, 0, 0] [0, 0, 0, x ^ 2, x, 1]", 2, true, SymbolicVerification.PROVED)]
    [TestCase("0;0;2;1;0;0|1;0;0;0;1;0|0;1;0;0;0;1|0;0;0;0;0;2|0;0;0;1;0;0|0;0;0;0;1;0", "x ^ 3 - 2 : [x ^ 2, x, 1, 0, 0, 0]", 2, false, SymbolicVerification.PASSED)]
    public async Task FindsTheEigenvectorsOfAllRootsAtOnce(string matrix, string expected, int multiplicity, bool isDiagonalizable, SymbolicVerification verification)
    {
        var result = await this.EigenvectorsOf(matrix);
        using (Assert.EnterMultipleScope())
        {
            Assert.That(Show(result), Is.EqualTo($"root of {expected}"));
            Assert.That(result.Eigenvalues![0].Multiplicity, Is.EqualTo(multiplicity));
            Assert.That(result.PolynomialVariable, Is.EqualTo("x"));
            Assert.That(result.IsDiagonalizable, Is.EqualTo(isDiagonalizable));
            Assert.That(result.IsComplete, Is.True);
            Assert.That(result.Condition, Is.Null);
            Assert.That(result.Verification, Is.EqualTo(verification));
            Assert.That(this.issues, Is.Empty);
        }
    }

    [Test]
    public async Task GivesDecimalsForPolynomialsWithoutAFormula()
    {
        var result = await this.EigenvectorsOf("0;0;0;0;1|1;0;0;0;1|0;1;0;0;0|0;0;1;0;0|0;0;0;1;0");
        using (Assert.EnterMultipleScope())
        {
            Assert.That(Show(result), Is.EqualTo("root of x ^ 5 - x - 1 : [1, x ^ 4, x ^ 3, x ^ 2, x]"));
            Assert.That(result.Eigenvalues![0].Vectors![0].Decimals, Has.Count.EqualTo(5));
            Assert.That(result.Eigenvalues![0].Vectors![0].Decimals[4], Is.EqualTo(new[] { "1", "1.8566748838545", "1.59056674048163", "1.36259857766493", "1.16730397826142" }));
            Assert.That(result.IsDiagonalizable, Is.True);
            Assert.That(result.IsComplete, Is.True);
            Assert.That(result.Verification, Is.EqualTo(SymbolicVerification.PROVED));
            Assert.That(this.issues, Is.Empty);
        }
    }

    /// <summary>
    /// Some entries of these eigenvectors are so much smaller than the terms they consist of that 25 digits take them for 0, although none of them is.
    /// </summary>
    [TestCase(1)]
    [TestCase(1_000_000)]
    public async Task ShowsNoTinyEntryAsZero(int distance)
    {
        const int SIZE = 20;
        var eigenvalues = (await this.EigenvectorsOf(MatrixTexts.Of(SIZE, SIZE, (row, column) => row == column ? $"{(row + 1) * distance}" : Math.Abs(row - column) == 1 ? "1" : "0"))).Eigenvalues!;
        var pairs = eigenvalues.SelectMany(eigenvalue => eigenvalue.Decimals.Zip(eigenvalue.Vectors![0].Decimals)).ToList();
        using (Assert.EnterMultipleScope())
        {
            Assert.That(this.issues, Is.Empty);
            Assert.That(pairs, Has.Count.EqualTo(SIZE));
            foreach (var (eigenvalue, entries) in pairs)
            {
                var value = double.Parse(eigenvalue, CultureInfo.InvariantCulture);
                double[] vector = [..entries.Select(entry => double.Parse(entry, CultureInfo.InvariantCulture))];
                Assert.That(entries, Has.None.EqualTo("0"));
                for (var row = 0; row < SIZE; row++)
                {
                    double[] terms = [(row + 1) * distance * vector[row], row > 0 ? vector[row - 1] : 0, row < SIZE - 1 ? vector[row + 1] : 0, -value * vector[row]];
                    Assert.That(Math.Abs(terms.Sum()), Is.LessThan(1e-12 * terms.Max(Math.Abs)), $"Row {row + 1} for the eigenvalue {eigenvalue}");
                }
            }
        }
    }

    /// <summary>
    /// The last row and the last column stand alone, so the eigenvectors of all other eigenvalues have an entry which is 0 whatever the root.
    /// </summary>
    [Test]
    public async Task ShowsAnEntryWhichIsZeroAsZero()
    {
        var result = await this.EigenvectorsOf("0;0;0;0;1;0|1;0;0;0;1;0|0;1;0;0;0;0|0;0;1;0;0;0|0;0;0;1;0;0|0;0;0;0;0;7");
        using (Assert.EnterMultipleScope())
        {
            Assert.That(result.Eigenvalues, Has.Count.EqualTo(2));
            Assert.That(result.Eigenvalues![1].Vectors![0].Decimals.Select(entries => entries[5]), Is.All.EqualTo("0"));
            Assert.That(this.issues, Is.Empty);
        }
    }

    /// <summary>
    /// The largest entry is so much larger than the smallest one that not even the most digits prove all of them.
    /// </summary>
    [Test]
    public async Task LeavesOutDecimalsWhichAreUncertain()
    {
        const int SIZE = 20;
        var result = await this.EigenvectorsOf(MatrixTexts.Of(SIZE, SIZE, (row, column) => row == column ? $"1{new string('0', row)}" : Math.Abs(row - column) == 1 ? "1" : "0"));
        var eigenvalue = result.Eigenvalues!.Single();
        using (Assert.EnterMultipleScope())
        {
            Assert.That(eigenvalue.Decimals, Has.Count.EqualTo(SIZE));
            Assert.That(eigenvalue.Vectors![0].Entries, Has.Count.EqualTo(SIZE));
            Assert.That(eigenvalue.Vectors![0].Decimals, Is.Empty);
            Assert.That(result.IsComplete, Is.True);
            Assert.That(this.issues, Is.EqualTo(new[] { "Eigenvalue 1: the terms of an entry of its eigenvectors nearly cancel at a root, so the digits stay uncertain, and there are no decimals for these eigenvectors." }));
        }
    }

    [TestCase("a;1|1;b", "(a + b - sqrt(a ^ 2 - 2 * a * b + b ^ 2 + 4)) / 2 : [a - b - sqrt(a ^ 2 - 2 * a * b + b ^ 2 + 4), 2] | (a + b + sqrt(a ^ 2 - 2 * a * b + b ^ 2 + 4)) / 2 : [a - b + sqrt(a ^ 2 - 2 * a * b + b ^ 2 + 4), 2]", null, true, SymbolicVerification.PROVED)]
    [TestCase("a;b|c;d", "(a + d - sqrt(a ^ 2 - 2 * a * d + 4 * b * c + d ^ 2)) / 2 : [a - d - sqrt(a ^ 2 - 2 * a * d + 4 * b * c + d ^ 2), 2 * c] | (a + d + sqrt(a ^ 2 - 2 * a * d + 4 * b * c + d ^ 2)) / 2 : [a - d + sqrt(a ^ 2 - 2 * a * d + 4 * b * c + d ^ 2), 2 * c]", "not c = 0", true, SymbolicVerification.PROVED)]
    [TestCase("a;b^2|1;a", "a - b : [-b, 1] | a + b : [b, 1]", null, true, SymbolicVerification.PROVED)]
    [TestCase("a;1|0;b", "a : [1, 0] | b : [1, b - a]", null, true, SymbolicVerification.PROVED)]
    [TestCase("a;1;2|0;sqrt(2);5|0;0;a", "a : [1, 0, 0] | sqrt(2) : [1, sqrt(2) - a, 0]", "not 2 * a + 5 - 2 * sqrt(2) = 0", false, SymbolicVerification.PASSED)]
    [TestCase("cos(t);-sin(t)|sin(t);cos(t)", "cos(t) - i * sin(t) : [-i, 1] | cos(t) + i * sin(t) : [i, 1]", null, true, SymbolicVerification.PASSED)]
    public async Task FindsEigenvectorsWithVariables(string matrix, string expected, string? condition, bool isDiagonalizable, SymbolicVerification verification)
    {
        var result = await this.EigenvectorsOf(matrix);
        using (Assert.EnterMultipleScope())
        {
            Assert.That(Show(result), Is.EqualTo(expected));
            Assert.That(result.Condition?.ToString(), Is.EqualTo(condition));
            Assert.That(result.IsDiagonalizable, Is.EqualTo(isDiagonalizable));
            Assert.That(result.Verification, Is.EqualTo(verification));
            Assert.That(this.issues, Is.EqualTo(condition is null ? [CAN_COINCIDE] : new[] { CAN_COINCIDE, VIOLATES_CONDITION }));
        }
    }

    /// <summary>
    /// For b = 0, the matrix is a * I, which has two eigenvectors.
    /// </summary>
    [Test]
    public async Task AFurtherEigenvectorNeedsAValueWhichTheConditionExcludes()
    {
        var result = await this.EigenvectorsOf("a;b|0;a");
        using (Assert.EnterMultipleScope())
        {
            Assert.That(Show(result), Is.EqualTo("a : [1, 0]"));
            Assert.That(result.Condition?.ToString(), Is.EqualTo("not b = 0"));
            Assert.That(result.IsDiagonalizable, Is.False);
            Assert.That(this.issues, Is.EqualTo(new[] { VIOLATES_CONDITION }));
        }
    }

    /// <remarks>
    /// Nine variables take values which have nothing to do with each other when the tool looks for common roots; otherwise, it would refuse the first one.
    /// </remarks>
    [TestCase("a;b;c|d;e;f|g;h;k", "[x ^ 2 - x * e - x * k + e * k - f * h, x * d - d * k + f * g, x * g + d * h - e * g]", true)]
    [TestCase("a;1;0|0;a;1|1;1;0", "[x ^ 2 - x * a - 1, 1, x - a]", false)]
    public async Task FindsEigenvectorsOfRootsWithVariables(string matrix, string expected, bool hasCondition)
    {
        var result = await this.EigenvectorsOf(matrix);
        using (Assert.EnterMultipleScope())
        {
            Assert.That(Show(result), Does.EndWith($" : {expected}"));
            Assert.That(result.Condition, hasCondition ? Is.Not.Null : Is.Null);
            Assert.That(result.IsComplete, Is.False);
            Assert.That(result.Verification, Is.AnyOf(SymbolicVerification.PROVED, SymbolicVerification.PASSED));
            Assert.That(this.issues, Is.EqualTo(hasCondition ? new[] { CAN_COINCIDE, VIOLATES_CONDITION, HAS_VARIABLES } : [CAN_COINCIDE, HAS_VARIABLES]));
        }
    }

    /// <summary>
    /// One vector after the other gives no eigenvector for one of the roots, sqrt(2), 1 + sqrt(2), 2 * sqrt(2), and 3 - sqrt(2), but a mixture of them does for each.
    /// </summary>
    [Test]
    public async Task ARootWhichMakesASingleVectorZeroIsNoObstacle()
    {
        // This is [[A, B], [B, A]], where A + B and A - B are triangular:
        string[] sum = ["sqrt(2)", "2", "0", "1 + sqrt(2)"];
        string[] difference = ["2*sqrt(2)", "0", "2", "3 - sqrt(2)"];
        var matrix = MatrixTexts.Of(4, 4, (row, column) => $"({sum[row % 2 * 2 + column % 2]} {(row / 2 == column / 2 ? "+" : "-")} ({difference[row % 2 * 2 + column % 2]}))/2");

        var result = await this.EigenvectorsOf(matrix);
        using (Assert.EnterMultipleScope())
        {
            Assert.That(result.Eigenvalues, Has.Count.EqualTo(1));
            Assert.That(result.Eigenvalues![0].Decimals, Is.EqualTo(new[] { "1.4142135623731", "1.5857864376269", "2.4142135623731", "2.82842712474619" }));
            Assert.That(result.Verification, Is.EqualTo(SymbolicVerification.PASSED));
        }

        AssertThatDecimalsAreEigenvectors(await SERVICE.ComputeAsync(_ => MatrixTexts.Read(matrix).Select(row => row.Select(entry => (Complex)entry.EvalNumerical()).ToArray()).ToArray()), result);
    }

    /// <summary>
    /// Computes with the decimals alone, which nothing of the exact arithmetic has a part in.
    /// </summary>
    [TestCase(2)]
    [TestCase(3)]
    [TestCase(4)]
    public async Task TheDecimalsAreEigenvectorsAsWell(int size)
    {
        var random = new Random(size);
        for (var run = 0; run < 12; run++)
        {
            var entries = Enumerable.Range(0, size).Select(_ => Enumerable.Range(0, size).Select(_ => random.Next(-5, 6)).ToArray()).ToArray();
            var result = await this.EigenvectorsOf(MatrixTexts.OfIntegers(size, size, (row, column) => entries[row][column]));
            using (Assert.EnterMultipleScope())
            {
                Assert.That(result.IsComplete, Is.True);
                Assert.That(result.Verification, Is.EqualTo(SymbolicVerification.PROVED).Or.EqualTo(SymbolicVerification.PASSED));
            }

            AssertThatDecimalsAreEigenvectors([..entries.Select(row => row.Select(entry => (Complex)entry).ToArray())], result);
        }
    }

    private static void AssertThatDecimalsAreEigenvectors(Complex[][] matrix, LinearAlgebraResult result)
    {
        foreach (var eigenvalue in result.Eigenvalues!)
        {
            var values = eigenvalue.Decimals.Count > 0 ? eigenvalue.Decimals : [eigenvalue.Text];
            foreach (var vector in eigenvalue.Vectors!)
                for (var index = 0; index < values.Count; index++)
                {
                    var value = ReadComplex(values[index]);
                    var entries = (vector.Decimals.Count > 0 ? vector.Decimals[index] : vector.Entries).Select(ReadComplex).ToArray();
                    var length = entries.Max(entry => entry.Magnitude);
                    using (Assert.EnterMultipleScope())
                    {
                        Assert.That(length, Is.GreaterThan(1e-6));
                        for (var row = 0; row < matrix.Length; row++)
                            Assert.That((matrix[row].Zip(entries, (left, right) => left * right).Aggregate(Complex.Zero, (sum, product) => sum + product) - value * entries[row]).Magnitude, Is.LessThan(1e-9 * length * (1 + value.Magnitude)));
                    }
                }
        }
    }

    /// <summary>
    /// Reads numbers such as 2, -i, and 0.5 - 1.5i.
    /// </summary>
    private static Complex ReadComplex(string text)
    {
        var compact = text.Replace(" ", string.Empty).Replace("*", string.Empty);
        if (!compact.EndsWith('i'))
            return double.Parse(compact, CultureInfo.InvariantCulture);

        var split = Math.Max(compact.LastIndexOf('+'), compact.LastIndexOf('-'));
        var real = split <= 0 ? 0 : double.Parse(compact[..split], CultureInfo.InvariantCulture);
        var imaginary = compact[Math.Max(split, 0)..^1];
        return new(real, imaginary is "" or "+" ? 1 : imaginary is "-" ? -1 : double.Parse(imaginary, CultureInfo.InvariantCulture));
    }

    /// <remarks>
    /// The matrix is S * J * S^-1 with integers, where J has the given blocks of Jordan: each has a single eigenvector.
    /// </remarks>
    [TestCase("2,1,1", 2, 3)]
    [TestCase("2,2", 2, 2)]
    [TestCase("3,1", -1, 2)]
    [TestCase("1,1,1,1", 5, 4)]
    [TestCase("4", 0, 1)]
    public async Task FindsAsManyEigenvectorsAsThereAreBlocks(string sizes, int value, int count)
    {
        const int SIZE = 4;
        int[] blocks = [..sizes.Split(',').Select(int.Parse)];
        HashSet<int> lastRows = [..blocks.Select((_, index) => blocks.Take(index + 1).Sum() - 1)];
        var jordan = Matrix((row, column) => row == column ? value : column == row + 1 && !lastRows.Contains(row) ? 1 : 0);

        // The inverse of a sum of rows is a difference of rows:
        var lower = Matrix((row, column) => row >= column ? 1 : 0);
        var lowerInverse = Matrix((row, column) => row == column ? 1 : row == column + 1 ? -1 : 0);
        var upper = Matrix((row, column) => row <= column ? 1 : 0);
        var upperInverse = Matrix((row, column) => row == column ? 1 : column == row + 1 ? -1 : 0);
        var product = Multiply(Multiply(Multiply(lower, upper), jordan), Multiply(upperInverse, lowerInverse));

        var result = await this.EigenvectorsOf(MatrixTexts.OfIntegers(SIZE, SIZE, (row, column) => product[row, column]));
        using (Assert.EnterMultipleScope())
        {
            Assert.That(result.Eigenvalues, Has.Count.EqualTo(1));
            Assert.That(result.Eigenvalues![0].Text, Is.EqualTo(value.ToString(CultureInfo.InvariantCulture)));
            Assert.That(result.Eigenvalues![0].Multiplicity, Is.EqualTo(SIZE));
            Assert.That(result.Eigenvalues![0].Vectors, Has.Count.EqualTo(count));
            Assert.That(result.IsDiagonalizable, Is.EqualTo(count == SIZE));
            Assert.That(result.Verification, Is.EqualTo(SymbolicVerification.PROVED));
        }

        return;

        int[,] Matrix(Func<int, int, int> entryAt)
        {
            var matrix = new int[SIZE, SIZE];
            for (var row = 0; row < SIZE; row++)
                for (var column = 0; column < SIZE; column++)
                    matrix[row, column] = entryAt(row, column);

            return matrix;
        }

        int[,] Multiply(int[,] left, int[,] right) => Matrix((row, column) => Enumerable.Range(0, SIZE).Sum(index => left[row, index] * right[index, column]));
    }

    [TestCase("integers", 1)]
    [TestCase("blocks", 6)]
    [TestCase("ones", 2)]
    [TestCase("identity", 1)]
    public async Task FindsEigenvectorsOfMatricesAsLargeAsTheLimits(string kind, int count)
    {
        const int SIZE = 20;
        var random = new Random(3);
        var result = await this.EigenvectorsOf(MatrixTexts.OfIntegers(SIZE, SIZE, (row, column) => kind switch
        {
            "integers" => random.Next(-9, 10),
            "blocks" => row / 4 == column / 4 ? random.Next(-9, 10) : 0,
            "ones" => 1,
            _ => row == column ? 1 : 0,
        }));

        using (Assert.EnterMultipleScope())
        {
            Assert.That(result.Eigenvalues, Has.Count.EqualTo(count));
            Assert.That(result.IsDiagonalizable, Is.True);
            Assert.That(result.IsComplete, Is.True);
            Assert.That(result.Verification, Is.EqualTo(SymbolicVerification.PROVED));
        }
    }
}