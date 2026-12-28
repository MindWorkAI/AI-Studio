using AIStudio.Tools.Mathematics;

using AngouriMath;
using AngouriMath.Core;

using Microsoft.Extensions.Logging.Abstractions;

namespace AIStudio.Tests.Tools.Mathematics;

/// <summary>
/// Checks the characteristic polynomial of a matrix and what follows from it: the exact result, its condition, and how far it was checked.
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
}