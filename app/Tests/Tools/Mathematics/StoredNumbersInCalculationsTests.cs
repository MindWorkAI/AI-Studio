using System.Globalization;

using AIStudio.Tests.Tools.ToolCalling;
using AIStudio.Tools.CalculationResults;
using AIStudio.Tools.Mathematics;
using AIStudio.Tools.ToolCallingSystem.ToolCallingImplementations.CalculationResults;

namespace AIStudio.Tests.Tools.Mathematics;

/// <summary>
/// Checks how linear_algebra computes numerically with the results it stored before, which numbers the runtime gets, and how far they may be off.
/// </summary>
[TestFixture]
public sealed class StoredNumbersInCalculationsTests : NumericalToolTestBase
{
    private const string STORED = """[["r1"]]""";

    private const string CONDITION_NUMBER = """{"success":true,"message":"","failure":"NONE","singular_values":{"values":[4,2],"error":1e-9,"rank":2,"groups":[],"condition":{"value":2,"error":1e-9},"left":null,"right":null,"vector_errors":[]} }""";

    private const string LINE = """{"success":true,"message":"","failure":"NONE","least_squares":{"rank":2,"solution":{"values":[1,2],"errors":[1e-9,1e-9],"residual":0.5,"residual_error":1e-9} } }""";

    [Test]
    public async Task ANumericalComputationTakesTheDecimalsOfAStoredResult()
    {
        await this.Place.AddAsync(NewDecimals(2, 15, 1.5e-9, ["1.50", "-2e-20"], ["0", "4"]));
        this.Runtime.ComputedMatrix = CONDITION_NUMBER;
        var result = await this.RunAsync("condition_number", STORED);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(this.Runtime.ComputedMatrices.Single(), Does.Contain(""""matrix":{"rows":2,"columns":2,"real":[1.5,-2E-20,0,4],"imaginary":null,"relative_error":0,"absolute_error":1.5E-09}""""));
            Assert.That(result["matrix"]!.GetValue<string>(), Is.EqualTo("r1"));
            Assert.That(result["condition_number"]!["decimal"]!.GetValue<string>(), Is.EqualTo("2.00000000"));
            Assert.That(result["verification"]!.GetValue<string>(), Is.EqualTo("passed"));
            Assert.That(result.ContainsKey("issues"), Is.False);
        }
    }

    [Test]
    public async Task AVectorOfDecimalsIsTheRightSide()
    {
        await this.Place.AddAsync(NewDecimals(1, 15, 1e-7, ["1"], ["3"], ["5.5"]));
        this.Runtime.ComputedMatrix = LINE;
        var result = await this.RunAsync("least_squares", """[["1","0"],["1","1"],["1","2"]]""", STORED);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(this.Runtime.ComputedMatrices.Single(), Does.Contain(""""right_side":{"rows":3,"columns":1,"real":[1,3,5.5],"imaginary":null,"relative_error":0,"absolute_error":1E-07}""""));
            Assert.That(result["vectors"]!.ToJsonString(), Is.EqualTo("""["r1"]"""));
            Assert.That(result["unknowns"]!["decimals"]!.ToJsonString(), Is.EqualTo("""["1.00000000","2.00000000"]"""));
        }
    }

    /// <summary>
    /// Exact entries become the closest floating-point numbers, so only formulas which take too long make do with their decimals.
    /// </summary>
    [Test]
    public async Task ExactEntriesAreRoundedOnlyOnce()
    {
        var longFormula = $"sqrt({string.Join(" + ", Enumerable.Repeat("1", 600))})";
        await this.Place.AddAsync(NewResult(2, 15, null, Row(["1/3", "sqrt(2)"], ["0.333333333333333", "1.4142135623731"]), Row([longFormula, "-7"], ["24.4948974278318", "-7"])));
        this.Runtime.ComputedMatrix = CONDITION_NUMBER;
        await this.RunAsync("condition_number", STORED);

        Assert.That(this.Runtime.ComputedMatrices.Single(), Does.Contain(""""real":[0.3333333333333333,1.4142135623730951,24.4948974278318,-7],"imaginary":null,"relative_error":5E-15,"absolute_error":0}""""));
    }

    [Test]
    public async Task ManyFormulasMakeDoWithTheirDecimals()
    {
        var rows = Enumerable.Range(0, 30).Select(row => Row([..Enumerable.Range(0, 30).Select(column => $"sqrt({row * 30 + column}.{new string('1', 40)})")], [..Enumerable.Repeat("1.5", 30)])).ToArray();
        await this.Place.AddAsync(NewResult(30, 15, null, rows));
        await this.Place.AddAsync(NewResult(30, null, null, [..rows.Select(row => row with { Decimals = null })]));
        this.Runtime.ComputedMatrix = CONDITION_NUMBER;
        await this.RunAsync("condition_number", STORED);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(this.Runtime.ComputedMatrices.Single(), Does.Contain("\"real\":[0.3333333333333333,").And.Contain(",1.5,1.5]").And.Contain("\"relative_error\":5E-15"));
            Assert.That(await this.RefusalAnywayAsync("condition_number", """[["r2"]]"""), Is.EqualTo("The stored result r2 (30 x 30 matrix) holds formulas with more than 20,000 characters together, or one with more than 2,000, and no decimals for them. This is too long for a numerical computation."));
        }
    }

    [Test]
    public async Task DecimalsOfASmallMatrixHaveNumericalEigenvaluesOnly()
    {
        await this.Place.AddAsync(NewDecimals(2, 15, 1e-12, ["0", "1.00 - 2.50i"], ["1.00 + 2.50i", "-3e-5i"]));
        this.Runtime.ComputedMatrix = """{"success":true,"message":"","failure":"NONE","eigenvalues":{"real":[-1,1],"imaginary":[0,0],"errors":[1e-12,1e-12],"groups":[],"vectors":null,"vector_errors":[]} }""";
        var result = await this.RunAsync("eigenvalues", STORED);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(this.Runtime.ComputedMatrices.Single(), Does.Contain(""""real":[0,1,1,0],"imaginary":[0,-2.5,2.5,-3E-05]""""));
            Assert.That(result["approximate"]!.GetValue<bool>(), Is.True);
            Assert.That(await this.RefusalAnywayAsync("determinant", STORED), Is.EqualTo("The stored result r1 (2 x 2 matrix) holds decimals only and no exact entries. Only eigenvalues, eigenvectors, svd, condition_number, and least_squares compute with decimals."));
            Assert.That(await this.RefusalAnywayAsync("svd", STORED), Is.EqualTo("Argument 'matrix, row 1, column 2' is '1.00 - 2.50i', but the operation 'svd' takes real numbers only."));
        }
    }

    [Test]
    public async Task ASmallExactMatrixStaysExact()
    {
        await this.Place.AddAsync(NewResult(2, 15, null, Row(["2", "0"], ["2", "0"]), Row(["0", "sqrt(2)"], ["0", "1.4142135623731"])));
        var result = await this.RunAsync("eigenvalues", STORED);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(this.Runtime.ComputedMatrices, Is.Empty);
            Assert.That(result["eigenvalues"]!.AsArray(), Has.Count.EqualTo(2));
        }
    }

    [TestCase("proved", "passed", null)]
    [TestCase("not_possible", "not_possible", "The stored result r1 was not checked, so nothing computed from it counts as checked.")]
    [TestCase("failed", "failed", "The stored result r1 failed its check, so nothing computed from it is reliable.")]
    public async Task TheCheckOfAStoredResultLimitsWhatIsComputedFromIt(string verification, string expected, string? issue)
    {
        await this.Place.AddAsync(NewDecimals(2, 15, 1e-12, ["1", "0"], ["0", "2"]));
        await this.EditAsync("r1", "\"verification\": \"passed\"", $"\"verification\": \"{verification}\"");
        this.Runtime.ComputedMatrix = CONDITION_NUMBER;
        var result = await this.RunAsync("condition_number", STORED);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(result["verification"]!.GetValue<string>(), Is.EqualTo(expected));
            Assert.That(Issues(result), Is.EqualTo(issue is null ? Array.Empty<string>() : [issue]));
        }
    }

    /// <summary>
    /// Vectors which belong to equal singular values are uncertain one by one, so their file promises nothing about any column.
    /// </summary>
    [Test]
    public async Task DecimalsWithoutAKnownErrorSaySoWhereverTheyGo()
    {
        var identity = string.Join(',', Enumerable.Range(0, 36).Select(position => position % 7 == 0 ? 1 : 0));
        this.Runtime.ComputedMatrix = $$"""
                                        {"success":true,"message":"","failure":"NONE","singular_values":{"values":[3,3,2,1,0.5,0.25],"error":1e-15,"rank":6,"groups":[[0,1]],"condition":{"value":12,"error":1e-14},
                                        "left":{"rows":6,"columns":6,"real":[{{identity}}],"imaginary":null},"right":{"rows":6,"columns":6,"real":[{{identity}}],"imaginary":null},"vector_errors":[null,null,1e-15,1e-15,1e-15,1e-15]} }
                                        """;
        await this.RunAsync("svd", Diagonal(6, "1"));
        await using (var reader = await this.Place.Store.OpenAsync(this.Place.Results[0], CancellationToken.None))
            Assert.That((reader.Header.Error, reader.Header.Digits), Is.EqualTo(((double?)null, (int?)null)));

        this.Runtime.ComputedMatrix = CONDITION_NUMBER;
        var condition = await this.RunAsync("condition_number", STORED);
        var readResult = new ReadResultTool(this.Guard);
        var read = (await readResult.ExecuteAsync(DescribedToolCall.Arguments("""{"id":"r1","find":"largest","value":"","from":1}"""), this.Context(readResult))).JsonContent!.AsObject();
        using (Assert.EnterMultipleScope())
        {
            Assert.That(this.Runtime.ComputedMatrices.Last(), Does.Contain(""""relative_error":5E-15,"absolute_error":0}""""));
            Assert.That(Issues(condition), Is.EqualTo(new[] { "It is not known how far the decimals of the stored result r1 may be off, so each error here counts only how they were rounded." }));
            Assert.That(Issues(read), Is.EqualTo(new[] { "It is not known how far these decimals may be off." }));
        }
    }

    [Test]
    public async Task AFileWhichCannotBeUsedIsRefusedBeforehand()
    {
        await this.Place.AddAsync(NewDecimals(2, 15, 1e-12, ["1", "0"], [null, "2"]));
        await this.Place.AddAsync(NewDecimals(2, 15, 1e-12, ["1", "0"], ["1.2.3", "2"]));
        await this.Place.AddAsync(NewDecimals(2, 15, 1e-12, ["1", "0"], ["0", "2"]));
        await this.EditAsync("r3", "\"error\": 1E-12", "\"error\": -1");
        await this.Place.AddAsync(NewDecimals(2, 15, 1e-12, ["1", "0"], ["1e999", "2"]));
        await this.Place.AddAsync(NewResult(2, 15, null, Row(["1", $"2*{SUSPICIOUS_PASSAGE}"], ["1", "2"])));

        using (Assert.EnterMultipleScope())
        {
            Assert.That(await this.RefusalAnywayAsync("svd", """[["r1"]]"""), Is.EqualTo("The entry in row 2, column 1 of the stored result r1 (2 x 2 matrix) is a missing value."));
            Assert.That(await this.RefusalAnywayAsync("svd", """[["r2"]]"""), Does.StartWith("The stored result r2 (2 x 2 matrix) cannot be read, since its file is damaged."));
            Assert.That(await this.RefusalAnywayAsync("svd", """[["r3"]]"""), Does.StartWith("The stored result r3 (2 x 2 matrix) cannot be read, since its file is damaged."));
            Assert.That(await this.RefusalAnywayAsync("svd", """[["r4"]]"""), Is.EqualTo("Argument 'matrix, row 2, column 1' is '1e999', but the tool computes with floating-point numbers here, which go up to about 1.8e308."));
            Assert.That(await this.RefusalAnywayAsync("svd", """[["r5"]]"""), Is.EqualTo("The stored result r5 (1 x 2 matrix) holds text which was removed as a possible prompt injection, so nothing can be computed with it."));
            Assert.That(this.Runtime.ComputedMatrices, Is.Empty);
        }
    }

    [Test]
    public async Task ALargeResultStaysUsable()
    {
        const int SIZE = 300;
        await this.Place.AddAsync(NewDecimals(SIZE, 15, 1e-12, [..Enumerable.Range(0, SIZE).Select(row => Enumerable.Range(1, SIZE).Select(column => ((row * SIZE + column) / 7.0).ToString("F9", CultureInfo.InvariantCulture)).ToArray())]));
        this.Runtime.ComputedMatrix = CONDITION_NUMBER;
        var result = await this.RunAsync("condition_number", STORED);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(result["row_count"]!.GetValue<int>(), Is.EqualTo(SIZE), "A million characters are more than an exact computation reads.");
            Assert.That(this.Runtime.ComputedMatrices.Single(), Does.Contain("\"real\":[0.142857143,0.285714286,"));
        }
    }

    [Test]
    public async Task TheConfirmationNamesTheStoredRightSideOfALargeSystem()
    {
        await this.Place.AddAsync(NewDecimals(1, 15, 1e-7, [..Enumerable.Repeat(new[] { "1.5" }, 30)]));
        var description = await this.Tool.DescribeCallAsync(DescribedToolCall.Arguments(Json("least_squares", $"[{string.Join(',', Enumerable.Repeat("""["1","2"]""", 30))}]", STORED)), DescribedToolCall.Context(calculationResults: this.Place.Store));

        Assert.That(DescribedToolCall.Show(description), Is.EqualTo("The AI wants to solve [30] linear equations with [2] unknowns as closely as possible, using the method of least squares. The first equation has the coefficients '[1, 2]', and the right sides are the stored result '[r1]'."));
    }

    private static CalculationResultRow Row(string?[] exact, string?[] decimals) => new() { Exact = [..exact], Decimals = [..decimals] };

    private static NewCalculationResult NewDecimals(int columnCount, int? digits, double? error, params string?[][] rows) => NewResult(columnCount, digits, error, [..rows.Select(row => new CalculationResultRow { Decimals = [..row] })]);

    private static NewCalculationResult NewResult(int columnCount, int? digits, double? error, params CalculationResultRow[] rows) => new("call-1", "linear_algebra", "eigenvectors", "eigenvectors", columnCount == 1 ? CalculationResultKind.VECTOR : CalculationResultKind.MATRIX, rows.Length, columnCount, digits, null, SymbolicVerification.PASSED, rows) { Error = error };

    private async Task EditAsync(string id, string oldText, string newText)
    {
        var text = await File.ReadAllTextAsync(this.Place.PathOf(id));
        Assert.That(text, Does.Contain(oldText), "The file has to hold what the test replaces.");
        await File.WriteAllTextAsync(this.Place.PathOf(id), text.Replace(oldText, newText, StringComparison.Ordinal));
    }

    private Task<string> RefusalAnywayAsync(string operation, string matrix) => DescribedToolCall.RefusalBeforehandAndInTheRun<ArgumentException>(this.Tool, Json(operation, matrix), DescribedToolCall.Context(calculationResults: this.Place.Store));
}