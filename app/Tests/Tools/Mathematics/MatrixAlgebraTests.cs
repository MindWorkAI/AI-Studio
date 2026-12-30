using System.Globalization;

using AIStudio.Tools.Mathematics;

using AngouriMath;
using AngouriMath.Core;

using Microsoft.Extensions.Logging.Abstractions;

namespace AIStudio.Tests.Tools.Mathematics;

/// <summary>
/// Checks every computation with matrices: its exact result, its decimals, its condition, and how far the result was checked.
/// </summary>
[TestFixture]
public sealed class MatrixAlgebraTests
{
    private static readonly MathComputationService SERVICE = new(NullLogger<MathComputationService>.Instance);

    private readonly List<string> issues = [];

    [SetUp]
    public void ForgetTheIssues() => this.issues.Clear();

    /// <summary>
    /// Reads matrices and computes with them.
    /// </summary>
    private async Task<LinearAlgebraResult> Compute(Func<MatrixAlgebra, IReadOnlyList<IReadOnlyList<Entity>>[], LinearAlgebraResult> compute, params string[] matrices) => await SERVICE.ComputeAsync(token =>
    {
        IReadOnlyList<IReadOnlyList<Entity>>[] read = [..matrices.Select(MatrixTexts.Read)];
        var doubtfulValues = new DoubtfulValues();
        var realEntryTest = new RealEntryTest(doubtfulValues, NullLogger.Instance, token);
        var domain = read.All(matrix => matrix.All(row => row.All(realEntryTest.IsReal))) ? Domain.Real : Domain.Complex;
        return compute(new(domain, doubtfulValues, this.issues, NullLogger.Instance, token), read);
    });

    private async Task<string> Refusal(Func<MatrixAlgebra, IReadOnlyList<IReadOnlyList<Entity>>[], LinearAlgebraResult> compute, params string[] matrices) => (await Assert.ThrowsAsync<MathComputationException>(() => this.Compute(compute, matrices)))!.Message;

    [Test]
    public async Task AddsSubtractsAndScalesMatrices()
    {
        var sum = await this.Compute((algebra, matrices) => algebra.Add(matrices[0], matrices[1]), "1;1/2|sqrt(2);a", "1/3;0.1|sqrt(8);-a");
        var difference = await this.Compute((algebra, matrices) => algebra.Subtract(matrices[0], matrices[1]), "1;1/2|3;4", "1/3;1/2|1;1");
        var multiple = await this.Compute((algebra, matrices) => algebra.Scale(matrices[0], matrices[1][0][0]), "1/2;x|2;0", "2/3");
        using (Assert.EnterMultipleScope())
        {
            Assert.That(sum.Text, Is.EqualTo("[[4/3, 3/5], [3 * sqrt(2), 0]]"));
            Assert.That(sum.Shape, Is.EqualTo(LinearAlgebraShape.MATRIX));
            Assert.That(sum.ColumnCount, Is.EqualTo(2));
            Assert.That(difference.Text, Is.EqualTo("[[2/3, 0], [2, 3]]"));
            Assert.That(difference.Latex, Is.EqualTo(@"\begin{bmatrix}\frac{2}{3} & 0 \\ 2 & 3\end{bmatrix}"));
            Assert.That(difference.Decimals, Is.EqualTo(new[] { "0.666666666666667", "0", "2", "3" }));
            Assert.That(difference.RoundedDecimals[0], Is.EqualTo("0.6667"));
            Assert.That(difference.Verification, Is.EqualTo(SymbolicVerification.PROVED));
            Assert.That(multiple.Text, Is.EqualTo("[[1/3, 2 * x / 3], [4/3, 0]]"));
            Assert.That(multiple.Decimals, Is.Empty, "An entry with a variable has no decimal, so none is given.");
            Assert.That(this.issues, Is.Empty);
        }
    }

    [TestCase("1;2|3;4", "5;6|7;8", "[[19, 22], [43, 50]]", SymbolicVerification.PROVED)]
    [TestCase("1;2;3", "1|2|3", "[[14]]", SymbolicVerification.PROVED)]
    [TestCase("1|2", "3;4", "[[3, 4], [6, 8]]", SymbolicVerification.PROVED)]
    [TestCase("a;b|c;d", "d;-b|-c;a", "[[a * d - b * c, 0], [0, a * d - b * c]]", SymbolicVerification.PROVED)]
    [TestCase("sqrt(2);1|0;sqrt(3)", "sqrt(2);0|1;sqrt(12)", "[[3, 2 * sqrt(3)], [sqrt(3), 6]]", SymbolicVerification.PASSED)]
    [TestCase("i;1|1;i", "i;1|1;i", "[[0, 2 * i], [2 * i, 0]]", SymbolicVerification.PASSED)]
    [TestCase("cos(pi/3);-sin(pi/3)|sin(pi/3);cos(pi/3)", "cos(pi/3);-sin(pi/3)|sin(pi/3);cos(pi/3)", "[[-1/2, -sqrt(3) / 2], [sqrt(3) / 2, -1/2]]", SymbolicVerification.PASSED)]
    public async Task MultipliesMatrices(string left, string right, string expected, SymbolicVerification verification)
    {
        var result = await this.Compute((algebra, matrices) => algebra.Multiply(matrices[0], matrices[1]), left, right);
        using (Assert.EnterMultipleScope())
        {
            Assert.That(result.Text, Is.EqualTo(expected));
            Assert.That(result.Verification, Is.EqualTo(verification));
            Assert.That(result.Condition, Is.Null);
            Assert.That(this.issues, Is.Empty);
        }
    }

    [Test]
    public async Task MultipliesAMatrixByAVector()
    {
        var result = await this.Compute((algebra, matrices) => algebra.MultiplyByVector(matrices[0], matrices[1][0]), "1;2;3|0;1/2;x", "1;1;2");
        using (Assert.EnterMultipleScope())
        {
            Assert.That(result.Shape, Is.EqualTo(LinearAlgebraShape.VECTOR));
            Assert.That(result.Text, Is.EqualTo("[9, (4 * x + 1) / 2]"));
            Assert.That(result.Entries, Has.Count.EqualTo(2));
            Assert.That(result.ColumnCount, Is.EqualTo(1));
            Assert.That(result.Verification, Is.EqualTo(SymbolicVerification.PROVED));
        }
    }

    [Test]
    public async Task TransposesAMatrixAndAddsUpItsDiagonal()
    {
        var transposed = await this.Compute((algebra, matrices) => algebra.Transpose(matrices[0]), "1;2;3|4;5;2^(3/2)");
        var trace = await this.Compute((algebra, matrices) => algebra.Trace(matrices[0]), "1/2;9|9;sqrt(2)");
        using (Assert.EnterMultipleScope())
        {
            Assert.That(transposed.Text, Is.EqualTo("[[1, 4], [2, 5], [3, 2 * sqrt(2)]]"));
            Assert.That(transposed.ColumnCount, Is.EqualTo(2));
            Assert.That(trace.Shape, Is.EqualTo(LinearAlgebraShape.NUMBER));
            Assert.That(trace.Entries, Is.Empty);
            Assert.That(trace.Decimals, Is.EqualTo(new[] { "1.9142135623731" }));
        }
    }

    [TestCase("1;2|3;4", "-2", SymbolicVerification.PROVED)]
    [TestCase("1;2|2;4", "0", SymbolicVerification.PROVED)]
    [TestCase("7", "7", SymbolicVerification.PROVED)]
    [TestCase("a;b|c;d", "a * d - b * c", SymbolicVerification.PROVED)]
    [TestCase("a-x;1|1;a-x", "a ^ 2 - 2 * a * x + x ^ 2 - 1", SymbolicVerification.PROVED)]
    [TestCase("sqrt(2);1|1;sqrt(2)", "1", SymbolicVerification.PASSED)]
    [TestCase("i;1|1;i", "-2", SymbolicVerification.PASSED)]
    [TestCase("0;-i|i;0", "-1", SymbolicVerification.PASSED)]
    [TestCase("1/t;1|0;t", "1", SymbolicVerification.PROVED)]
    [TestCase("cos(t);-sin(t)|sin(t);cos(t)", "1", SymbolicVerification.PASSED)]
    [TestCase("2;1;0;0;0|1;2;1;0;0|0;1;2;1;0|0;0;1;2;1|0;0;0;1;2", "6", SymbolicVerification.PROVED)]
    [TestCase("sqrt(2);1;0;0;0|1;sqrt(2);1;0;0|0;1;sqrt(2);1;0|0;0;1;sqrt(2);1|0;0;0;1;sqrt(2)", "-sqrt(2)", SymbolicVerification.PASSED)]
    [TestCase("x;1;0;0;0|1;x;1;0;0|0;1;x;1;0|0;0;1;x;1|0;0;0;1;x", "x ^ 5 - 4 * x ^ 3 + 3 * x", SymbolicVerification.PASSED)]
    [TestCase("i;1;0;0;0|1;i;1;0;0|0;1;i;1;0|0;0;1;i;1|0;0;0;1;i", "8 * i", SymbolicVerification.PASSED)]
    public async Task ComputesDeterminants(string matrix, string expected, SymbolicVerification verification)
    {
        var result = await this.Compute((algebra, matrices) => algebra.Determinant(matrices[0]), matrix);
        using (Assert.EnterMultipleScope())
        {
            Assert.That(result.Shape, Is.EqualTo(LinearAlgebraShape.NUMBER));
            Assert.That(result.Text, Is.EqualTo(expected));
            Assert.That(result.Verification, Is.EqualTo(verification));
            Assert.That(result.Condition?.Stringize(), matrix.Contains("1/t", StringComparison.Ordinal) ? Is.EqualTo("not t = 0") : Is.Null);
            Assert.That(this.issues, Is.Empty);
        }
    }

    [TestCase("2;1|1;2", "[[2/3, -1/3], [-1/3, 2/3]]", null, SymbolicVerification.PROVED)]
    [TestCase("4", "[[1/4]]", null, SymbolicVerification.PROVED)]
    [TestCase("t;1|1;t", "[[t / (t ^ 2 - 1), -1 / (t ^ 2 - 1)], [-1 / (t ^ 2 - 1), t / (t ^ 2 - 1)]]", "not (t + 1) * (t - 1) = 0", SymbolicVerification.PROVED)]
    [TestCase("cos(t);-sin(t)|sin(t);cos(t)", "[[cos(t), sin(t)], [-sin(t), cos(t)]]", null, SymbolicVerification.PASSED)]
    [TestCase("cos(pi/3);-sin(pi/3)|sin(pi/3);cos(pi/3)", "[[1/2, sqrt(3) / 2], [-sqrt(3) / 2, 1/2]]", null, SymbolicVerification.PASSED)]
    [TestCase("1;sqrt(2)|sqrt(2);1", "[[-1, sqrt(2)], [sqrt(2), -1]]", null, SymbolicVerification.PASSED)]
    [TestCase("1;i|0;2", "[[1, -i / 2], [0, 1/2]]", null, SymbolicVerification.PROVED)]
    public async Task InvertsMatrices(string matrix, string expected, string? condition, SymbolicVerification verification)
    {
        var result = await this.Compute((algebra, matrices) => algebra.Invert(matrices[0]), matrix);
        using (Assert.EnterMultipleScope())
        {
            Assert.That(result.Text, Is.EqualTo(expected));
            Assert.That(result.Condition?.Stringize(), Is.EqualTo(condition));
            Assert.That(result.Verification, Is.EqualTo(verification));
            Assert.That(this.issues, condition is null ? Is.Empty : Is.EqualTo(new[] { "For values which violate the condition, the matrix has no inverse." }));
        }
    }

    [Test]
    public async Task InvertsAMatrixWithATinyPivot()
    {
        // The library behind the tool takes the determinant for 0, see AngouriMathMatrixBehaviorTests:
        var result = await this.Compute((algebra, matrices) => algebra.Invert(matrices[0]), "sqrt(2);1|2;sqrt(2) + sin(1/10^20)");
        using (Assert.EnterMultipleScope())
        {
            Assert.That(result.Verification, Is.EqualTo(SymbolicVerification.PASSED));
            Assert.That(result.RoundedDecimals, Is.EqualTo(new[] { "100000000000000000000", "-70710000000000000000", "-141400000000000000000", "100000000000000000000" }));
        }
    }

    [Test]
    public async Task RefusesToInvertASingularMatrix()
    {
        var numbers = await this.Refusal((algebra, matrices) => algebra.Invert(matrices[0]), "1;2|2;4");
        var variables = await this.Refusal((algebra, matrices) => algebra.Invert(matrices[0]), "a;b|2*a;2*b");
        var digits = await this.Refusal((algebra, matrices) => algebra.Invert(matrices[0]), "sin(1)^2 + cos(1)^2;1|1;1");
        using (Assert.EnterMultipleScope())
        {
            Assert.That(numbers, Is.EqualTo("The matrix has no inverse: its determinant is 0."));
            Assert.That(variables, Is.EqualTo("The matrix has no inverse: its determinant is 0."));
            Assert.That(digits, Does.StartWith("The tool finds no inverse of the matrix"));
        }
    }

    [Test]
    public async Task RaisesAMatrixToANegativePower()
    {
        var fibonacci = await this.Compute((algebra, matrices) => algebra.Power(matrices[0], -10), "1;1|1;0");
        var first = await this.Compute((algebra, matrices) => algebra.Power(matrices[0], -1), "2;1|1;2");
        var condition = await this.Compute((algebra, matrices) => algebra.Power(matrices[0], -2), "t;0|0;1");
        var refusal = await this.Refusal((algebra, matrices) => algebra.Power(matrices[0], -3), "1;2|2;4");
        using (Assert.EnterMultipleScope())
        {
            Assert.That(fibonacci.Text, Is.EqualTo("[[34, -55], [-55, 89]]"));
            Assert.That(fibonacci.Verification, Is.EqualTo(SymbolicVerification.PROVED));
            Assert.That(first.Text, Is.EqualTo("[[2/3, -1/3], [-1/3, 2/3]]"));
            Assert.That(condition.Text, Is.EqualTo("[[1 / t ^ 2, 0], [0, 1]]"));
            Assert.That(condition.Condition?.Stringize(), Is.EqualTo("not t = 0"));
            Assert.That(refusal, Is.EqualTo("The matrix has no inverse: its determinant is 0."));
        }
    }

    /// <summary>
    /// Matrices with a fixed pattern of random numbers, as large as the limits allow. The check of the tool confirms each of them.
    /// </summary>
    [TestCase(20, "")]
    [TestCase(10, "sqrt(2)")]
    [TestCase(10, "pi")]
    [TestCase(10, "x")]
    public async Task InvertsMatricesAsLargeAsTheLimits(int size, string factor)
    {
        var random = new Random(size + factor.Length);
        var matrix = MatrixTexts.Of(size, size, (row, column) =>
        {
            var number = random.Next(-9, 10).ToString(CultureInfo.InvariantCulture);
            return factor is "" || (factor is "x" && row != column) ? number : $"{number} + {factor}";
        });

        var inverse = await this.Compute((algebra, matrices) => algebra.Invert(matrices[0]), matrix);
        var determinant = await this.Compute((algebra, matrices) => algebra.Determinant(matrices[0]), matrix);
        using (Assert.EnterMultipleScope())
        {
            Assert.That(inverse.Verification, factor is "" ? Is.EqualTo(SymbolicVerification.PROVED) : Is.AnyOf(SymbolicVerification.PASSED, SymbolicVerification.PROVED));
            Assert.That(inverse.Entries, Has.Count.EqualTo(size * size));
            Assert.That(determinant.Verification, factor is "" ? Is.EqualTo(SymbolicVerification.PROVED) : Is.EqualTo(SymbolicVerification.PASSED));
        }
    }

    [TestCase(0, "[[1, 0], [0, 1]]")]
    [TestCase(1, "[[1, 1], [1, 0]]")]
    [TestCase(2, "[[2, 1], [1, 1]]")]
    [TestCase(10, "[[89, 55], [55, 34]]")]
    [TestCase(90, "[[4660046610375530309, 2880067194370816120], [2880067194370816120, 1779979416004714189]]")]
    public async Task RaisesAMatrixToAPower(int exponent, string expected)
    {
        var result = await this.Compute((algebra, matrices) => algebra.Power(matrices[0], exponent), "1;1|1;0");
        using (Assert.EnterMultipleScope())
        {
            Assert.That(result.Text, Is.EqualTo(expected));
            Assert.That(result.Verification, Is.EqualTo(SymbolicVerification.PROVED));
            Assert.That(this.issues, Is.Empty);
        }
    }

    [Test]
    public async Task ChecksOnlySomeEntriesOfAPowerWithManySteps()
    {
        var result = await this.Compute((algebra, matrices) => algebra.Power(matrices[0], 100), MatrixTexts.OfIntegers(10, 10, (row, column) => (row * column + 3) % 7 - 3));
        using (Assert.EnterMultipleScope())
        {
            Assert.That(result.Verification, Is.EqualTo(SymbolicVerification.PASSED));
            Assert.That(this.issues, Has.Count.EqualTo(1));
            Assert.That(this.issues[0], Does.Contain("only some of the entries"));
        }
    }

    [Test]
    public async Task SimplifiesFormulasAndKeepsTinyNumbers()
    {
        var rotation = await this.Compute((algebra, matrices) => algebra.Multiply(matrices[0], matrices[1]), "cos(t);-sin(t)|sin(t);cos(t)", "cos(t);sin(t)|-sin(t);cos(t)");
        var tiny = await this.Compute((algebra, matrices) => algebra.Multiply(matrices[0], matrices[1]), "1;sin(1/10^20)", "2|1");
        using (Assert.EnterMultipleScope())
        {
            Assert.That(rotation.Text, Is.EqualTo("[[1, 0], [0, 1]]"));
            Assert.That(rotation.Verification, Is.Not.EqualTo(SymbolicVerification.FAILED));
            Assert.That(tiny.Text, Does.Contain("sin"));
        }
    }

    [Test]
    public async Task NamesTheDivisorsOfTheEntriesAsCondition()
    {
        var result = await this.Compute((algebra, matrices) => algebra.Multiply(matrices[0], matrices[1]), "1/(t-1);1|0;2/(t^2-1)", "t-1;0|0;1");
        using (Assert.EnterMultipleScope())
        {
            Assert.That(result.Text, Is.EqualTo("[[1, 1], [0, 2 / (t ^ 2 - 1)]]"));
            Assert.That(result.Condition?.Stringize(), Is.EqualTo("not (t - 1) * (t + 1) = 0"));
        }
    }

    /// <summary>
    /// A power of zero is 1, but 0^0 has no value.
    /// </summary>
    [Test]
    public async Task NamesTheBaseOfAPowerOfZeroAsCondition()
    {
        var result = await this.Compute((algebra, matrices) => algebra.Transpose(matrices[0]), "t^0;2|3;4");
        using (Assert.EnterMultipleScope())
        {
            Assert.That(result.Text, Is.EqualTo("[[1, 3], [2, 4]]"));
            Assert.That(result.Condition?.Stringize(), Is.EqualTo("not t = 0"));
        }
    }

    [Test]
    public async Task RefusesMatricesBeyondTheLimitOfTheirEntries()
    {
        var numbers = await this.Refusal((algebra, matrices) => algebra.Transpose(matrices[0]), MatrixTexts.OfIntegers(2, 21, (_, column) => column));
        var roots = await this.Refusal((algebra, matrices) => algebra.Transpose(matrices[0]), MatrixTexts.Of(11, 2, (row, _) => row == 10 ? "sqrt(2)" : "1"));
        var variables = await this.Refusal((algebra, matrices) => algebra.Transpose(matrices[0]), MatrixTexts.Of(11, 11, (row, column) => row == column ? "x" : "1"));
        var allowed = await this.Compute((algebra, matrices) => algebra.Transpose(matrices[0]), MatrixTexts.OfIntegers(20, 20, (row, column) => row - column));
        using (Assert.EnterMultipleScope())
        {
            Assert.That(numbers, Is.EqualTo("The matrix has 2 rows and 21 columns, but the tool computes exactly with at most 20 rows and columns when every entry is a fraction."));
            Assert.That(roots, Does.Contain("at most 10 rows and columns when an entry has a root"));
            Assert.That(variables, Does.Contain("at most 10 rows and columns when an entry has variables"));
            Assert.That(allowed.Entries, Has.Count.EqualTo(400));
            Assert.That(allowed.Verification, Is.EqualTo(SymbolicVerification.PROVED));
        }
    }

    [Test]
    public async Task RefusesAPowerWithTooManyDigits()
    {
        var refusal = await this.Refusal((algebra, matrices) => algebra.Power(matrices[0], 1000), "10^6;1|1;1/10^6");
        Assert.That(refusal, Does.StartWith("The exact power may contain numbers with about"));
    }

    [Test]
    public async Task LeavesOutTheTextOfALongMatrix()
    {
        var entry = $"1{new string('0', 99)}";
        var result = await this.Compute((algebra, matrices) => algebra.Transpose(matrices[0]), MatrixTexts.Of(15, 15, (_, _) => entry));
        using (Assert.EnterMultipleScope())
        {
            Assert.That(result.Text, Is.Null, "15 * 15 entries with 100 digits have more characters than MathLimits.MAX_RESULT_LENGTH.");
            Assert.That(result.Latex, Is.Null);
            Assert.That(result.Entries, Has.Count.EqualTo(225));
            Assert.That(result.Decimals[0], Is.EqualTo("1e+99"));
        }
    }
}