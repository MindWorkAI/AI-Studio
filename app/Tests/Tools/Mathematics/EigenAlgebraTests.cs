using AIStudio.Tools.Mathematics;

using AngouriMath;
using AngouriMath.Core;

using Microsoft.Extensions.Logging.Abstractions;

namespace AIStudio.Tests.Tools.Mathematics;

/// <summary>
/// Checks the characteristic polynomial, the eigenvalues, and the eigenvectors of a matrix: the exact result, its condition, and how far it was checked.
/// </summary>
[TestFixture]
public sealed class EigenAlgebraTests
{
    private static readonly MathComputationService SERVICE = new(NullLogger<MathComputationService>.Instance);

    private readonly List<string> issues = [];

    [SetUp]
    public void ForgetTheIssues() => this.issues.Clear();

    /// <summary>
    /// Reads a matrix and computes with it.
    /// </summary>
    private async Task<LinearAlgebraResult> Compute(Func<EigenAlgebra, IReadOnlyList<IReadOnlyList<Entity>>, LinearAlgebraResult> compute, string matrix) => await SERVICE.ComputeAsync(token =>
    {
        var read = MatrixTexts.Read(matrix);
        var doubtfulValues = new DoubtfulValues();
        var realEntryTest = new RealEntryTest(doubtfulValues, NullLogger.Instance, token);
        var domain = read.All(row => row.All(realEntryTest.IsReal)) ? Domain.Real : Domain.Complex;
        return compute(new(domain, doubtfulValues, this.issues, NullLogger.Instance, token), read);
    });

    [TestCase("5", "x - 5", SymbolicVerification.PROVED)]
    [TestCase("2;1|1;2", "x ^ 2 - 4 * x + 3", SymbolicVerification.PROVED)]
    [TestCase("0;1|-1;0", "x ^ 2 + 1", SymbolicVerification.PROVED)]
    [TestCase("1/2;0|0;1/3", "x ^ 2 - 5/6 * x + 1/6", SymbolicVerification.PROVED)]
    [TestCase("a;b|c;d", "x ^ 2 - (a + d) * x + a * d - b * c", SymbolicVerification.PROVED)]
    [TestCase("1;2;3|4;5;6|7;8;10", "x ^ 3 - 16 * x ^ 2 - 12 * x + 3", SymbolicVerification.PROVED)]
    [TestCase("0;0;0|0;0;0|0;0;0", "x ^ 3", SymbolicVerification.PROVED)]
    [TestCase("sqrt(2);1|1;0", "x ^ 2 - sqrt(2) * x - 1", SymbolicVerification.PROVED)]
    [TestCase("0;-i|i;0", "x ^ 2 - 1", SymbolicVerification.PASSED)]
    [TestCase("cos(t);-sin(t)|sin(t);cos(t)", "x ^ 2 - 2 * cos(t) * x + 1", SymbolicVerification.PASSED)]
    [TestCase("2;1;0;0;0|1;2;1;0;0|0;1;2;1;0|0;0;1;2;1|0;0;0;1;2", "x ^ 5 - 10 * x ^ 4 + 36 * x ^ 3 - 56 * x ^ 2 + 35 * x - 6", SymbolicVerification.PROVED)]
    [TestCase("a;1;0;0;0|0;a;1;0;0|0;0;a;1;0|0;0;0;a;1|1;0;0;0;a", "x ^ 5 - 5 * a * x ^ 4 + 10 * a ^ 2 * x ^ 3 - 10 * a ^ 3 * x ^ 2 + 5 * a ^ 4 * x - (a ^ 5 + 1)", SymbolicVerification.PASSED)]
    public async Task ComputesCharacteristicPolynomials(string matrix, string expected, SymbolicVerification verification)
    {
        var result = await this.Compute((algebra, rows) => algebra.CharacteristicPolynomial(rows), matrix);
        using (Assert.EnterMultipleScope())
        {
            Assert.That(result.Text, Is.EqualTo(expected));
            Assert.That(result.PolynomialVariable, Is.EqualTo("x"));
            Assert.That(result.Shape, Is.EqualTo(LinearAlgebraShape.NUMBER));
            Assert.That(result.Decimals, Is.Empty);
            Assert.That(result.Condition, Is.Null);
            Assert.That(result.Verification, Is.EqualTo(verification));
            Assert.That(this.issues, Is.Empty);
        }
    }

    [TestCase("x;1|1;0", "t", "t ^ 2 - x * t - 1")]
    [TestCase("x;t|s;z", "x_1", "x_1 ^ 2 - (x + z) * x_1 + x * z - t * s")]
    [TestCase("x;t;s|z;x_1;0|0;0;1", "x_2", null)]
    public async Task TheVariableOfThePolynomialIsNoneOfTheMatrix(string matrix, string variable, string? expected)
    {
        var result = await this.Compute((algebra, rows) => algebra.CharacteristicPolynomial(rows), matrix);
        using (Assert.EnterMultipleScope())
        {
            Assert.That(result.PolynomialVariable, Is.EqualTo(variable));
            Assert.That(result.Text, expected is null ? Does.StartWith($"{variable} ^ 3") : Is.EqualTo(expected));
            Assert.That(result.Verification, Is.EqualTo(SymbolicVerification.PROVED));
        }
    }

    [Test]
    public async Task TheConditionOfAPolynomialComesFromTheDivisorsInTheMatrix()
    {
        var result = await this.Compute((algebra, rows) => algebra.CharacteristicPolynomial(rows), "1/a;1|1;0");
        using (Assert.EnterMultipleScope())
        {
            Assert.That(result.Text, Is.EqualTo("x ^ 2 - 1 / a * x - 1"));
            Assert.That(result.Condition?.ToString(), Is.EqualTo("not a = 0"));
            Assert.That(result.Verification, Is.EqualTo(SymbolicVerification.PROVED));
        }
    }

    /// <remarks>
    /// The variable of the polynomial takes no part in the limit for a matrix with variables. With 50 digits in each entry, the polynomial
    /// has numbers with 1,000 digits, for which a proof takes too long.
    /// </remarks>
    [TestCase(20, "", 10, SymbolicVerification.PROVED)]
    [TestCase(20, "/", 100, SymbolicVerification.PROVED)]
    [TestCase(20, "10^50", 10, SymbolicVerification.PASSED)]
    [TestCase(10, "/", 1_000, SymbolicVerification.PROVED)]
    [TestCase(10, "sqrt(2)", 10, SymbolicVerification.PASSED)]
    [TestCase(10, "a", 10, SymbolicVerification.PASSED)]
    public async Task ComputesPolynomialsOfMatricesAsLargeAsTheLimits(int size, string kind, int range, SymbolicVerification verification)
    {
        var random = new Random(size + range);
        var matrix = MatrixTexts.Of(size, size, (row, column) => kind switch
        {
            "/" => $"{random.Next(-range, range)}/{random.Next(1, range)}",
            "" => $"{random.Next(-range, range)}",
            "10^50" => $"{random.Next(1, range)}{new string('7', 49)}",
            _ => row == column ? $"{random.Next(-range, range)} + {kind}" : $"{random.Next(-range, range)}",
        });

        var result = await this.Compute((algebra, rows) => algebra.CharacteristicPolynomial(rows), matrix);
        using (Assert.EnterMultipleScope())
        {
            Assert.That(result.Verification, Is.EqualTo(verification));
            Assert.That(result.Text, Does.StartWith($"x ^ {size}"));
        }
    }

    /// <summary>
    /// One text for all eigenvalues: each with its multiplicity after a colon, and its decimals in brackets.
    /// </summary>
    private static string Show(LinearAlgebraResult result) => string.Join(" | ", result.Eigenvalues!.Select(eigenvalue =>
        $"{(eigenvalue.IsRootOf ? "root of " : string.Empty)}{eigenvalue.Text} : {eigenvalue.Multiplicity}{(eigenvalue.Decimals.Count == 0 ? string.Empty : $" [{string.Join("; ", eigenvalue.Decimals)}]")}"));

    [TestCase("5", "5 : 1", SymbolicVerification.PROVED)]
    [TestCase("2;1|1;2", "1 : 1 | 3 : 1", SymbolicVerification.PROVED)]
    [TestCase("1;1|0;1", "1 : 2", SymbolicVerification.PROVED)]
    [TestCase("1;0|0;1", "1 : 2", SymbolicVerification.PROVED)]
    [TestCase("1/2;0|0;1/3", "1/3 : 1 [0.333333333333333] | 1/2 : 1 [0.5]", SymbolicVerification.PROVED)]
    [TestCase("2;1|1;1", "(3 - sqrt(5)) / 2 : 1 [0.381966011250105] | (3 + sqrt(5)) / 2 : 1 [2.61803398874989]", SymbolicVerification.PROVED)]
    [TestCase("0;1|-1;0", "-i : 1 | i : 1", SymbolicVerification.PROVED)]
    [TestCase("1;1|-1;1", "1 - i : 1 | 1 + i : 1", SymbolicVerification.PROVED)]
    [TestCase("0;-i|i;0", "-1 : 1 | 1 : 1", SymbolicVerification.PASSED)]
    [TestCase("0;0;0|0;0;0|0;0;0", "0 : 3", SymbolicVerification.PROVED)]
    [TestCase("1;2;3|4;5;6|7;8;9", "(15 - 3 * sqrt(33)) / 2 : 1 [-1.11684396980704] | 0 : 1 | (15 + 3 * sqrt(33)) / 2 : 1 [16.116843969807]", SymbolicVerification.PROVED)]
    [TestCase("sqrt(2);0|0;1", "1 : 1 | sqrt(2) : 1 [1.4142135623731]", SymbolicVerification.PROVED)]
    [TestCase("sqrt(2);1|0;sqrt(2)", "sqrt(2) : 2 [1.4142135623731]", SymbolicVerification.PROVED)]
    [TestCase("2;1;0;0|1;1;0;0|0;0;2;1|0;0;1;1", "(3 - sqrt(5)) / 2 : 2 [0.381966011250105] | (3 + sqrt(5)) / 2 : 2 [2.61803398874989]", SymbolicVerification.PROVED)]
    [TestCase("1;2;3|4;5;6|7;8;10", "root of x ^ 3 - 16 * x ^ 2 - 12 * x + 3 : 1 [-0.905740179521758; 0.19824686339701; 16.7074933161247]", SymbolicVerification.PROVED)]
    [TestCase("7;0;0;0|5;0;0;2|5;1;0;0|5;0;1;0", "7 : 1 | root of x ^ 3 - 2 : 1 [-0.629960524947437 - 1.09112363597172i; -0.629960524947437 + 1.09112363597172i; 1.25992104989487]", SymbolicVerification.PROVED)]
    public async Task FindsEigenvaluesOfNumbers(string matrix, string expected, SymbolicVerification verification)
    {
        var result = await this.Compute((algebra, rows) => algebra.Eigenvalues(rows), matrix);
        using (Assert.EnterMultipleScope())
        {
            Assert.That(Show(result), Is.EqualTo(expected));
            Assert.That(result.Shape, Is.EqualTo(LinearAlgebraShape.NONE));
            Assert.That(result.IsComplete, Is.True);
            Assert.That(result.Digits, Is.EqualTo(15));
            Assert.That(result.PolynomialVariable, Is.EqualTo(expected.Contains("root of", StringComparison.Ordinal) ? "x" : null));
            Assert.That(result.Condition, Is.Null);
            Assert.That(result.Verification, Is.EqualTo(verification));
            Assert.That(this.issues, Is.Empty);
        }
    }

    private const string CAN_COINCIDE = "For some values of the variables, different eigenvalues can become the same one, whose multiplicity is then the sum of theirs.";

    [TestCase("a;b|c;d", "(a + d - sqrt(a ^ 2 - 2 * a * d + 4 * b * c + d ^ 2)) / 2 : 1 | (a + d + sqrt(a ^ 2 - 2 * a * d + 4 * b * c + d ^ 2)) / 2 : 1", SymbolicVerification.PROVED)]
    [TestCase("a;1|0;b", "a : 1 | b : 1", SymbolicVerification.PROVED)]
    [TestCase("a;b^2|1;a", "a - b : 1 | a + b : 1", SymbolicVerification.PROVED)]
    [TestCase("x;1|1;0", "(x - sqrt(x ^ 2 + 4)) / 2 : 1 | (x + sqrt(x ^ 2 + 4)) / 2 : 1", SymbolicVerification.PROVED)]
    [TestCase("a;1;2|0;sqrt(2);5|0;0;a", "a : 2 | sqrt(2) : 1 [1.4142135623731]", SymbolicVerification.PROVED)]
    [TestCase("cos(t);-sin(t)|sin(t);cos(t)", "cos(t) - i * sin(t) : 1 | cos(t) + i * sin(t) : 1", SymbolicVerification.PASSED)]
    public async Task FindsEigenvaluesWithVariables(string matrix, string expected, SymbolicVerification verification)
    {
        var result = await this.Compute((algebra, rows) => algebra.Eigenvalues(rows), matrix);
        using (Assert.EnterMultipleScope())
        {
            Assert.That(Show(result), Is.EqualTo(expected));
            Assert.That(result.IsComplete, Is.True);
            Assert.That(result.Verification, Is.EqualTo(verification));
            Assert.That(this.issues, Is.EqualTo(new[] { CAN_COINCIDE }));
        }
    }

    [Test]
    public async Task ASingleEigenvalueCannotBecomeAnotherOne()
    {
        var result = await this.Compute((algebra, rows) => algebra.Eigenvalues(rows), "1/a;1|0;1/a");
        using (Assert.EnterMultipleScope())
        {
            Assert.That(Show(result), Is.EqualTo("1 / a : 2"));
            Assert.That(result.Condition?.ToString(), Is.EqualTo("not a = 0"));
            Assert.That(this.issues, Is.Empty);
        }
    }

    /// <summary>
    /// Beyond the second degree, only the polynomial and its decimals tell the eigenvalues, and with variables only the polynomial.
    /// </summary>
    [TestCase("0;0;0;0;1|1;0;0;0;1|0;1;0;0;0|0;0;1;0;0|0;0;0;1;0", "root of x ^ 5 - x - 1 : 1 [-0.764884433600585 - 0.352471546031726i; -0.764884433600585 + 0.352471546031726i; 0.181232444469875 - 1.08395410131771i; 0.181232444469875 + 1.08395410131771i; 1.16730397826142]", null, null)]
    [TestCase("a;1;0|0;a;1|1;1;0", "root of x ^ 3 - 2 * a * x ^ 2 + (a ^ 2 - 1) * x + a - 1 : 1", CAN_COINCIDE, "Eigenvalue 1: the polynomial has variables, so there are neither values nor decimals for its roots.")]
    public async Task SomeEigenvaluesStayRootsOfAPolynomial(string matrix, string expected, string? note, string? issue)
    {
        var result = await this.Compute((algebra, rows) => algebra.Eigenvalues(rows), matrix);
        using (Assert.EnterMultipleScope())
        {
            Assert.That(Show(result), Is.EqualTo(expected));
            Assert.That(result.IsComplete, Is.EqualTo(issue is null));
            Assert.That(result.PolynomialVariable, Is.EqualTo("x"));
            Assert.That(result.Verification, Is.EqualTo(SymbolicVerification.PROVED));
            Assert.That(this.issues, Is.EqualTo(new[] { note, issue }.OfType<string>()));
        }
    }

    /// <remarks>
    /// Each of these needs a way of its own: the first is no product, which a prime number tells; the second has five blocks;
    /// the third has each eigenvalue twice, although no zero tells; and with the last, only comparing exact values is fast enough.
    /// </remarks>
    [TestCase("fractions", 1, SymbolicVerification.PROVED)]
    [TestCase("blocks", 5, SymbolicVerification.PROVED)]
    [TestCase("twice", 1, SymbolicVerification.PROVED)]
    [TestCase("long", 1, SymbolicVerification.PASSED)]
    public async Task FindsEigenvaluesOfMatricesAsLargeAsTheLimits(string kind, int count, SymbolicVerification verification)
    {
        const int SIZE = 20;
        var random = new Random(3);
        var half = Enumerable.Range(0, SIZE * SIZE / 4).Select(_ => random.Next(-9, 10)).ToArray();
        var matrix = MatrixTexts.Of(SIZE, SIZE, (row, column) => kind switch
        {
            "fractions" => $"{random.Next(-99, 100)}/{random.Next(1, 100)}",
            "blocks" => row / 4 == column / 4 ? $"{random.Next(-99, 100)}/{random.Next(1, 100)}" : "0",

            // This is [[B, 0], [0, B]] with every second row added to the one before it, and the columns in turn:
            "twice" => $"{Twice(row, column) + (row % 2 == 0 ? Twice(row + 1, column) : 0) - (column % 2 == 1 ? Twice(row, column - 1) + (row % 2 == 0 ? Twice(row + 1, column - 1) : 0) : 0)}",
            _ => $"{random.Next(1, 10)}{new string('7', 49)}",
        });

        var result = await this.Compute((algebra, rows) => algebra.Eigenvalues(rows), matrix);
        using (Assert.EnterMultipleScope())
        {
            Assert.That(result.Eigenvalues, Has.Count.EqualTo(count));
            Assert.That(result.Eigenvalues!.All(eigenvalue => eigenvalue.Multiplicity == (kind == "twice" ? 2 : 1)), Is.True);
            Assert.That(result.IsComplete, Is.True);
            Assert.That(result.Eigenvalues!.Sum(eigenvalue => eigenvalue.Multiplicity * eigenvalue.Decimals.Distinct().Count()), Is.EqualTo(SIZE));
            Assert.That(result.Verification, Is.EqualTo(verification));
        }

        // The rows and columns of the two copies of B alternate:
        int Twice(int row, int column) => row % 2 == column % 2 ? half[row / 2 * (SIZE / 2) + column / 2] : 0;
    }

    [Test]
    public void RefusesAPolynomialWithTooManyDigits()
    {
        var random = new Random(7);
        var matrix = MatrixTexts.Of(20, 20, (_, _) => string.Concat(Enumerable.Range(0, 120).Select(_ => random.Next(1, 10))));

        Assert.That(async () => await this.Compute((algebra, rows) => algebra.Eigenvalues(rows), matrix), Throws.TypeOf<MathComputationException>().With.Message.Contains("digits, but"));
    }
}