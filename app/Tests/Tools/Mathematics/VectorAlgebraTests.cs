using System.Globalization;

using AIStudio.Tools.Mathematics;

using AngouriMath;
using AngouriMath.Core;

using Microsoft.Extensions.Logging.Abstractions;

namespace AIStudio.Tests.Tools.Mathematics;

/// <summary>
/// Checks every computation with vectors: its exact result, its decimals, and how far the result was checked.
/// </summary>
[TestFixture]
public sealed class VectorAlgebraTests
{
    private static readonly MathComputationService SERVICE = new(NullLogger<MathComputationService>.Instance);

    private readonly List<string> issues = [];

    [SetUp]
    public void ForgetTheIssues() => this.issues.Clear();

    /// <summary>
    /// Reads vectors whose entries are separated by semicolons, and computes with them.
    /// </summary>
    private async Task<LinearAlgebraResult> Compute(Func<VectorAlgebra, IReadOnlyList<Entity>[], LinearAlgebraResult> compute, params string[] vectors) => await SERVICE.ComputeAsync(token =>
    {
        IReadOnlyList<Entity>[] read = [..vectors.Select(vector => (IReadOnlyList<Entity>)[..vector.Split(';').Select(entry => VectorEntryReader.Read(entry, "vectors"))])];
        var doubtfulValues = new DoubtfulValues();
        var realEntryTest = new RealEntryTest(doubtfulValues, NullLogger.Instance, token);
        var domain = read.All(vector => vector.All(realEntryTest.IsReal)) ? Domain.Real : Domain.Complex;
        return compute(new(domain, doubtfulValues, this.issues, NullLogger.Instance, token), read);
    });

    private async Task<string> Refusal(Func<VectorAlgebra, IReadOnlyList<Entity>[], LinearAlgebraResult> compute, params string[] vectors) => (await Assert.ThrowsAsync<MathComputationException>(() => this.Compute(compute, vectors)))!.Message;

    private static string Entries(int count, Func<int, string> entry) => string.Join(';', Enumerable.Range(1, count).Select(entry));

    private static string Number(int number) => number.ToString(CultureInfo.InvariantCulture);

    [TestCase("1;1;0", "1/3;0.1;sqrt(2)", "[4/3, 11/10, sqrt(2)]", SymbolicVerification.PROVED)]
    [TestCase("a;b", "a;1", "[2 * a, 1 + b]", SymbolicVerification.PROVED)]
    [TestCase("i;1", "1;-i", "[1 + i, 1 - i]", SymbolicVerification.PASSED)]
    public async Task AddsVectors(string first, string second, string expected, SymbolicVerification verification)
    {
        var result = await this.Compute((algebra, vectors) => algebra.Add(vectors), first, second);
        using (Assert.EnterMultipleScope())
        {
            Assert.That(result.Text, Is.EqualTo(expected));
            Assert.That(result.Verification, Is.EqualTo(verification));
            Assert.That(this.issues, Is.Empty);
        }
    }

    [Test]
    public async Task SubtractsScalesAndCombinesVectors()
    {
        var difference = await this.Compute((algebra, vectors) => algebra.Subtract(vectors[0], vectors[1]), "a;b;1/2", "a;1;1/3");
        var scaled = await this.Compute((algebra, vectors) => algebra.Combine(vectors[1], [vectors[0]]), "1/3;sqrt(2);x", "3");
        var combined = await this.Compute((algebra, vectors) => algebra.Combine(vectors[2], [vectors[0], vectors[1]]), "1;0", "0;1", "2;-1/2");
        using (Assert.EnterMultipleScope())
        {
            Assert.That(difference.Text, Is.EqualTo("[0, b - 1, 1/6]"));
            Assert.That(difference.Decimals, Is.Empty, "An entry with a variable has no decimal, so none is given.");
            Assert.That(scaled.Text, Is.EqualTo("[1, 3 * sqrt(2), 3 * x]"));
            Assert.That(combined.Text, Is.EqualTo("[2, -1/2]"));
            Assert.That(combined.Latex, Does.Contain("bmatrix"));
            Assert.That(combined.Decimals, Is.EqualTo(new[] { "2", "-0.5" }));
            Assert.That(combined.Digits, Is.EqualTo(ResultDecimals.DIGITS));
        }
    }

    [TestCase("1;2;3", "4;5;6", "32")]
    [TestCase("sqrt(2);sqrt(3)", "sqrt(2);sqrt(12)", "8")]
    [TestCase("a;b", "-b;a", "0")]
    [TestCase("sin(x);cos(x)", "sin(x);cos(x)", "1")]
    public async Task MultipliesVectorsToANumber(string first, string second, string expected)
    {
        var result = await this.Compute((algebra, vectors) => algebra.Dot(vectors[0], vectors[1]), first, second);
        using (Assert.EnterMultipleScope())
        {
            Assert.That(result.Text, Is.EqualTo(expected));
            Assert.That(result.Verification, Is.AnyOf(SymbolicVerification.PROVED, SymbolicVerification.PASSED));
        }
    }

    [TestCase("1;2;3", "4;5;6", "[-3, 6, -3]", SymbolicVerification.PROVED)]
    [TestCase("a;b;c", "x;y;z", "[b * z - c * y, c * x - a * z, a * y - b * x]", SymbolicVerification.PROVED)]
    [TestCase("sqrt(2);1;0", "1;sqrt(2);3", "[3, (-3) * sqrt(2), 1]", SymbolicVerification.PASSED)]
    [TestCase("sqrt(-2);1;i", "1;x;3", "[3 - i * x, i - sqrt(-2) * 3, sqrt(-2) * x - 1]", SymbolicVerification.PROVED)]
    [TestCase("(-8)^(1/3);1;i", "1;x;3", "[3 - i * x, 6 + i, (-2) * x - 1]", SymbolicVerification.PASSED)]
    public async Task MultipliesVectorsToAVector(string first, string second, string expected, SymbolicVerification verification)
    {
        var result = await this.Compute((algebra, vectors) => algebra.Cross(vectors[0], vectors[1]), first, second);
        using (Assert.EnterMultipleScope())
        {
            Assert.That(result.Text, Is.EqualTo(expected));
            Assert.That(result.Verification, Is.EqualTo(verification));
            Assert.That(this.issues, Is.Empty);
        }
    }

    [TestCase(VectorNorm.EUCLIDEAN, "3;4", "5", "5")]
    [TestCase(VectorNorm.EUCLIDEAN, "1;-2;3", "sqrt(14)", "3.74165738677394")]
    [TestCase(VectorNorm.EUCLIDEAN, "a;b", "sqrt(a ^ 2 + b ^ 2)", null)]
    [TestCase(VectorNorm.EUCLIDEAN, "0;0", "0", "0")]
    [TestCase(VectorNorm.MANHATTAN, "1;-2;3", "6", "6")]
    [TestCase(VectorNorm.MANHATTAN, "a;-2", "2 + abs(a)", null)]
    [TestCase(VectorNorm.MANHATTAN, "1-sqrt(2);-pi", "sqrt(2) - 1 + pi", "3.55580621596289")]
    [TestCase(VectorNorm.MAXIMUM, "1;-2;3/2", "2", "2")]
    [TestCase(VectorNorm.MAXIMUM, "sqrt(2);-sqrt(3);1", "sqrt(3)", "1.73205080756888")]
    [TestCase(VectorNorm.MAXIMUM, "a;-3;b;2", "max(max(abs(a), abs(b)), 3)", null)]
    public async Task MeasuresALength(VectorNorm norm, string vector, string expected, string? number)
    {
        var result = await this.Compute((algebra, vectors) => algebra.Norm(vectors[0], norm), vector);
        using (Assert.EnterMultipleScope())
        {
            Assert.That(result.Text, Is.EqualTo(expected));
            Assert.That(result.Decimals, Is.EqualTo(number is null ? [] : new[] { number }));
            Assert.That(result.Verification, Is.AnyOf(SymbolicVerification.PROVED, SymbolicVerification.PASSED));
            Assert.That(this.issues, Is.Empty);
        }
    }

    [TestCase(VectorNorm.EUCLIDEAN, "5")]
    [TestCase(VectorNorm.MANHATTAN, "7")]
    [TestCase(VectorNorm.MAXIMUM, "4")]
    public async Task MeasuresADistance(VectorNorm norm, string expected)
    {
        var result = await this.Compute((algebra, vectors) => algebra.Distance(vectors[0], vectors[1], norm), "1;2", "4;6");
        using (Assert.EnterMultipleScope())
        {
            Assert.That(result.Text, Is.EqualTo(expected));
            Assert.That(result.Verification, Is.EqualTo(SymbolicVerification.PROVED));
        }
    }

    [TestCase("3;4", "[3/5, 4/5]", null)]
    [TestCase("1/3;1/4", "[4/5, 3/5]", null)]
    [TestCase("1;2;3", "[sqrt(14) / 14, sqrt(14) / 7, 3/14 * sqrt(14)]", null)]
    [TestCase("1/10^400;0", "[1, 0]", null)]
    [TestCase("a;b", "[a / sqrt(a ^ 2 + b ^ 2), b / sqrt(a ^ 2 + b ^ 2)]", "not (a = 0 and b = 0)")]
    [TestCase("a;1", "[a / sqrt(1 + a ^ 2), 1 / sqrt(1 + a ^ 2)]", null)]
    public async Task NormalizesAVector(string vector, string expected, string? condition)
    {
        var result = await this.Compute((algebra, vectors) => algebra.Normalize(vectors[0]), vector);
        using (Assert.EnterMultipleScope())
        {
            Assert.That(result.Text, Is.EqualTo(expected));
            Assert.That(result.Condition?.Stringize(), Is.EqualTo(condition));
            Assert.That(result.Verification, Is.AnyOf(SymbolicVerification.PROVED, SymbolicVerification.PASSED));
            Assert.That(this.issues, Is.Empty);
        }
    }

    [TestCase("1;2;3", "4;5;6", "[128/77, 160/77, 192/77]", null)]
    [TestCase("a;b", "1;0", "[a, 0]", null)]
    [TestCase("a;b", "c;d", "[c * (a * c + b * d) / (c ^ 2 + d ^ 2), d * (a * c + b * d) / (c ^ 2 + d ^ 2)]", "not (c = 0 and d = 0)")]
    public async Task ProjectsAVector(string first, string second, string expected, string? condition)
    {
        var result = await this.Compute((algebra, vectors) => algebra.Project(vectors[0], vectors[1]), first, second);
        using (Assert.EnterMultipleScope())
        {
            Assert.That(result.Text, Is.EqualTo(expected));
            Assert.That(result.Condition?.Stringize(), Is.EqualTo(condition));
            Assert.That(result.Verification, Is.EqualTo(SymbolicVerification.PROVED));
        }
    }

    [TestCase("1;2", "2;4", "0", "0", "0")]
    [TestCase("1;0", "1;sqrt(3)", "pi / 3", "1.0471975511966", "60")]
    [TestCase("1;0", "0;5", "pi / 2", "1.5707963267949", "90")]
    [TestCase("1;0", "-sqrt(3);1", "5/6 * pi", "2.61799387799149", "150")]
    [TestCase("1;2", "-3;-6", "pi", "3.14159265358979", "180")]
    [TestCase("1;0", "cos(pi/5);sin(pi/5)", "pi / 5", "0.628318530717959", "36")]
    [TestCase("sqrt(2);1", "2*sqrt(2);2", "0", "0", "0")]
    [TestCase("sqrt(2)+sqrt(3);1", "sqrt(5+2*sqrt(6));1", "0", "0", "0")]
    [TestCase("a;a", "a;0", "pi / 4", "0.785398163397448", "45")]
    public async Task FindsAnExactAngle(string first, string second, string expected, string radians, string degrees)
    {
        var result = await this.Compute((algebra, vectors) => algebra.Angle(vectors[0], vectors[1]), first, second);
        using (Assert.EnterMultipleScope())
        {
            Assert.That(result.Text, Is.EqualTo(expected));
            Assert.That(result.Decimals, Is.EqualTo(new[] { radians }));
            Assert.That(result.Degrees, Is.EqualTo(degrees));
            Assert.That(result.ExactDegrees?.Stringize(), Is.EqualTo(degrees));
            Assert.That(result.Verification, Is.AnyOf(SymbolicVerification.PROVED, SymbolicVerification.PASSED));
            Assert.That(this.issues, Is.Empty);
        }
    }

    [Test]
    public async Task GivesAnyOtherAngleThroughAnInverseFunction()
    {
        var numbers = await this.Compute((algebra, vectors) => algebra.Angle(vectors[0], vectors[1]), "1;2;3", "4;5;6");
        var variables = await this.Compute((algebra, vectors) => algebra.Angle(vectors[0], vectors[1]), "1;0", "t;0");
        using (Assert.EnterMultipleScope())
        {
            Assert.That(numbers.Text, Is.EqualTo("arccos(16/77 * sqrt(22))"));
            Assert.That(numbers.Decimals, Is.EqualTo(new[] { "0.225726128552734" }));
            Assert.That(numbers.Degrees, Is.EqualTo("12.9331544918991"));
            Assert.That(numbers.ExactDegrees, Is.Null);
            Assert.That(variables.Text, Is.EqualTo("arccos(t / sqrt(t ^ 2))"), "The angle is 0 or pi, depending on the sign of t.");
            Assert.That(variables.Condition?.Stringize(), Is.EqualTo("not t = 0"));
            Assert.That(variables.Decimals, Is.Empty);
            Assert.That(variables.Degrees, Is.Null);
        }
    }

    [TestCase("1;0", "10^12;1", "1e-12", "5.72957795130823e-11")]
    [TestCase("1;0", "10^20;1", "1e-20", "5.72957795130823e-19")]
    [TestCase("1;0", "10^600;1", "1e-600", "5.72957795130823e-599")]
    [TestCase("sqrt(2);1", "2*sqrt(2);2+1/10^30", "2.35702260395516e-31", "1.35047447423566e-29")]
    public async Task KeepsATinyAngle(string first, string second, string radians, string degrees)
    {
        // AngouriMath takes each of these angles for exactly 0:
        var result = await this.Compute((algebra, vectors) => algebra.Angle(vectors[0], vectors[1]), first, second);
        using (Assert.EnterMultipleScope())
        {
            Assert.That(result.Text, Does.StartWith("arc"));
            Assert.That(result.Decimals, Is.EqualTo(new[] { radians }));
            Assert.That(result.Degrees, Is.EqualTo(degrees));
            Assert.That(result.ExactDegrees, Is.Null);
        }
    }

    [TestCase("0;0")]
    [TestCase("x-x;0")]
    [TestCase("sqrt(2)*sqrt(3)-sqrt(6);0")]
    public async Task RefusesTheDirectionOfAZeroVector(string zero)
    {
        using (Assert.EnterMultipleScope())
        {
            Assert.That(await this.Refusal((algebra, vectors) => algebra.Normalize(vectors[0]), zero), Is.EqualTo("Every entry of vector 1 evaluates to 0, but a zero vector has no direction."));
            Assert.That(await this.Refusal((algebra, vectors) => algebra.Angle(vectors[0], vectors[1]), "1;0", zero), Is.EqualTo("Every entry of vector 2 evaluates to 0, but a zero vector has no direction."));
            Assert.That(await this.Refusal((algebra, vectors) => algebra.Project(vectors[0], vectors[1]), "1;0", zero), Is.EqualTo("Every entry of vector 2 evaluates to 0, but nothing can be projected onto a zero vector."));
        }
    }

    [Test]
    public async Task DoesNotTakeATinyVectorForZero()
    {
        var result = await this.Compute((algebra, vectors) => algebra.Normalize(vectors[0]), "exp(-3000);0");
        using (Assert.EnterMultipleScope())
        {
            Assert.That(result.Decimals[0], Is.EqualTo("1"));
            Assert.That(result.Verification, Is.Not.EqualTo(SymbolicVerification.FAILED));
        }
    }

    [Test]
    public async Task NamesEveryConditionOnce()
    {
        var sum = await this.Compute((algebra, vectors) => algebra.Add(vectors), "x/x;x/x;y/y", "1;x;1");
        Assert.That(sum.Condition?.Stringize(), Is.EqualTo("not x = 0 and not y = 0"));
    }

    [Test]
    public async Task ReportsAnEntryTheLibraryRounds()
    {
        // AngouriMath simplifies this entry to 2, and the check finds that:
        var result = await this.Compute((algebra, vectors) => algebra.Add(vectors), "1;2+sin(1/10^20)", "1;0");
        using (Assert.EnterMultipleScope())
        {
            Assert.That(result.Verification, Is.EqualTo(SymbolicVerification.FAILED));
            Assert.That(this.issues, Has.Some.StartsWith("Entry 2 of the result does not hold: the entry before simplifying it is "));
        }
    }

    [Test]
    public async Task RefusesALargeResultBeforeComputingIt()
    {
        var variables = Entries(100, number => $"x_{Number(number)}");
        using (Assert.EnterMultipleScope())
        {
            Assert.That(await this.Refusal((algebra, vectors) => algebra.Normalize(vectors[0]), variables), Is.EqualTo("The result would have 60,300 numbers, variables, and operations before it is simplified, but at most 5,000 are computed exactly."));
            Assert.That(await this.Refusal((algebra, vectors) => algebra.Project(vectors[0], vectors[1]), variables, variables), Does.EndWith("but at most 5,000 are computed exactly."));
        }
    }

    [Test]
    public async Task LeavesTheRestOfALargeResultUnsimplified()
    {
        const string ISSUE = "Parts of the result were computed, but not simplified, since they are too large.";
        var variables = await this.Compute((algebra, vectors) => algebra.Normalize(vectors[0]), Entries(20, number => $"x_{Number(number)}"));
        var hasIssue = this.issues.Remove(ISSUE);
        var numbers = await this.Compute((algebra, vectors) => algebra.Angle(vectors[0], vectors[1]), Entries(100, number => $"sin({Number(number)})"), Entries(100, number => $"ln({Number(number + 1)})"));
        using (Assert.EnterMultipleScope())
        {
            Assert.That(hasIssue, Is.True);
            Assert.That(variables.Verification, Is.EqualTo(SymbolicVerification.PASSED));
            Assert.That(this.issues, Is.EqualTo(new[] { ISSUE }));
            Assert.That(numbers.Digits, Is.EqualTo(ResultDecimals.DIGITS));
            Assert.That(numbers.Verification, Is.EqualTo(SymbolicVerification.PASSED));
        }
    }

    [Test]
    public async Task ComputesWithAHundredEntries()
    {
        var length = await this.Compute((algebra, vectors) => algebra.Norm(vectors[0], VectorNorm.EUCLIDEAN), Entries(100, number => $"sqrt({Number(number)})"));
        var normalized = await this.Compute((algebra, vectors) => algebra.Normalize(vectors[0]), Entries(100, Number));
        using (Assert.EnterMultipleScope())
        {
            Assert.That(length.Text, Is.EqualTo("5 * sqrt(202)"), "The terms of a long sum are simplified one by one.");
            Assert.That(normalized.Decimals, Has.Count.EqualTo(100));
            Assert.That(normalized.Verification, Is.EqualTo(SymbolicVerification.PASSED));
            Assert.That(this.issues, Is.Empty);
        }
    }

    [Test]
    public async Task RoundsTheValueAndNotItsDecimals()
    {
        // With 15 digits, the entry reads 0.12345, and half of the last digit of that would round to the even 0.1234:
        var result = await this.Compute((algebra, vectors) => algebra.Combine(vectors[1], [vectors[0]]), "1/8;0.12345000000000001;12345;1/3+i/7", "1");
        using (Assert.EnterMultipleScope())
        {
            Assert.That(result.Entries, Has.Count.EqualTo(4));
            Assert.That(result.Decimals, Is.EqualTo(new[] { "0.125", "0.12345", "12345", "0.333333333333333 + 0.142857142857143i" }));
            Assert.That(result.RoundedDecimals, Is.EqualTo(new[] { "0.125", "0.1235", "12340", "0.3333 + 0.1429i" }));
        }
    }
}