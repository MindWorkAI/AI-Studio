using System.Diagnostics;
using System.Globalization;

using AIStudio.Tools.Mathematics;
using AIStudio.Tools.Mathematics.NumericalMatrices;
using AIStudio.Tools.Rust;

using Microsoft.Extensions.Logging.Abstractions;

namespace AIStudio.Tests.Tools.Mathematics.NumericalMatrices;

/// <summary>
/// Checks which floating-point numbers the entries of a large matrix become.
/// </summary>
[TestFixture]
public sealed class NumericalEntriesTests
{
    private static readonly MathComputationService SERVICE = new(NullLogger<MathComputationService>.Instance);

    private static NumericalEntries Entries(params string[] texts)
    {
        var entries = new NumericalEntries(1, texts.Length, position => $"matrix, row 1, column {position + 1}");
        foreach (var text in texts)
            entries.Add(text);

        return entries;
    }

    private static Task<NumericalMatrix> ReadAsync(params string[] texts) => SERVICE.ComputeAsync(token => Entries(texts).ToMatrix(token));

    private static async Task<string> RefusalAsync(params string[] texts) => (await Assert.ThrowsAsync<MathComputationException>(() => ReadAsync(texts)))!.Message;

    [Test]
    public void DecimalsAndFractionsOfIntegersTakeNoComputation()
    {
        var entries = Entries("1", "-2.5", "+.5", "6.02214076e+23", "1/3", "-2 / 3", "9007199254740992/3");
        var matrix = entries.ToMatrix(CancellationToken.None);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(entries.HasFormulas, Is.False);
            Assert.That(matrix.Real, Is.EqualTo(new[] { 1, -2.5, 0.5, 6.02214076e+23, 1.0 / 3, -2.0 / 3, 9007199254740992.0 / 3 }));
            Assert.That((matrix.Rows, matrix.Columns, matrix.Imaginary, matrix.RelativeError, matrix.AbsoluteError), Is.EqualTo((1, 7, (IReadOnlyList<double>?)null, 0.0, 0.0)));
        }
    }

    [Test]
    public async Task FormulasAreComputedWithAllDigitsOfAFloatingPointNumber()
    {
        var matrix = await ReadAsync("sqrt(2)", "pi", "2 + 3*i", "9007199254740993/7", "0.1/3", "1", "sqrt(2)", "sin(1)^2 + cos(1)^2 - 1", "-i");

        using (Assert.EnterMultipleScope())
        {
            Assert.That(matrix.Real, Is.EqualTo(new[] { Math.Sqrt(2), Math.PI, 2, 1286742750677284.75, 0.1 / 3, 1, Math.Sqrt(2), 0, 0 }).Within(1).Ulps);
            Assert.That(matrix.Imaginary, Is.EqualTo(new[] { 0.0, 0, 3, 0, 0, 0, 0, 0, -1 }));
        }
    }

    /// <summary>
    /// A number next to 0 loses digits, which the runtime has to know.
    /// </summary>
    [TestCase("1e-320")]
    [TestCase("-1e-400")]
    [TestCase("1/10^400")]
    public async Task ATinyEntryIsOffByAsMuchAsTheSmallestNumber(string entry)
    {
        using (Assert.EnterMultipleScope())
        {
            Assert.That((await ReadAsync(entry)).AbsoluteError, Is.EqualTo(double.Epsilon));
            Assert.That((await ReadAsync("0", "0.000e-999", "0/7", "1 - 1")).AbsoluteError, Is.Zero);
        }
    }

    [Test]
    public async Task RefusesWhatNoFloatingPointNumberCanBe()
    {
        using (Assert.EnterMultipleScope())
        {
            Assert.That(() => Entries("1", "1e309"), Throws.TypeOf<MathComputationException>().With.Message.EqualTo("Argument 'matrix, row 1, column 2' is '1e309', but the tool computes with floating-point numbers here, which go up to about 1.8e308."));
            Assert.That(await RefusalAsync("1", "10^400"), Is.EqualTo("Argument 'matrix, row 1, column 2' is '10^400', but the tool computes with floating-point numbers here, which go up to about 1.8e308."));
            Assert.That(await RefusalAsync("1", "x + 1"), Is.EqualTo("Argument 'matrix, row 1, column 2' is 'x + 1', but the tool computes numerically with this matrix, which takes numbers only. With variables, it computes exactly, with at most 10 rows and columns."));
            Assert.That(await RefusalAsync("1/0"), Does.StartWith("Argument 'matrix, row 1, column 1' is '1 / 0', which has no finite value"));
            Assert.That(await RefusalAsync("2x"), Does.StartWith("Argument 'matrix, row 1, column 1' has no operator between"));
        }
    }

    [TestCase("x + 1", "Argument 'vectors, entry 1 of vector 1' is 'x + 1', but the operation 'least_squares' takes numbers only.")]
    [TestCase("2 - i", "Argument 'vectors, entry 1 of vector 1' is '2 - i', but the operation 'least_squares' takes real numbers only.")]
    [TestCase("sqrt(-2)", "Argument 'vectors, entry 1 of vector 1' is 'sqrt(-2)', but the operation 'least_squares' takes real numbers only.")]
    public async Task AnOperationForRealNumbersRefusesOthers(string text, string expected)
    {
        var entries = new NumericalEntries(1, 1, position => $"vectors, entry {position + 1} of vector 1", "least_squares");
        entries.Add(text);

        Assert.That((await Assert.ThrowsAsync<MathComputationException>(() => SERVICE.ComputeAsync(entries.ToMatrix)))!.Message, Is.EqualTo(expected));
    }

    [Test]
    public void ALargeMatrixOfDecimalsIsReadInNoTime()
    {
        string[] texts = [..Enumerable.Range(0, MathLimits.MAX_NUMERICAL_INPUT_LENGTH / 20).Select(number => (Math.Sin(number) * 1e5).ToString("F13", CultureInfo.InvariantCulture))];
        var watch = Stopwatch.StartNew();
        var entries = Entries(texts);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(entries.HasFormulas, Is.False);
            Assert.That(watch.Elapsed, Is.LessThan(TimeSpan.FromSeconds(2)));
        }
    }

    [Test]
    public async Task AsManyFormulasAsOneCallTakesAreComputedInTime()
    {
        string[] texts = [..Enumerable.Range(1_000, MathLimits.MAX_MATRIX_INPUT_LENGTH / 10).Select(number => $"sqrt({number}.5)".PadRight(10))];
        var watch = Stopwatch.StartNew();
        var matrix = await ReadAsync(texts);
        TestContext.Out.WriteLine($"{texts.Length} formulas took {watch.Elapsed.TotalSeconds:F1} seconds.");

        using (Assert.EnterMultipleScope())
        {
            Assert.That(matrix.Real[0], Is.EqualTo(Math.Sqrt(1_000.5)));
            Assert.That(watch.Elapsed, Is.LessThan(MathComputationService.DEFAULT_TIME_BUDGET / 2));
        }
    }
}