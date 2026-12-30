using System.Globalization;
using System.Text.Json.Nodes;

using AIStudio.Chat;
using AIStudio.Provider;
using AIStudio.Settings;
using AIStudio.Tests.Tools.CalculationResults;
using AIStudio.Tests.Tools.ToolCalling;
using AIStudio.Tools.CalculationResults;
using AIStudio.Tools.Mathematics;
using AIStudio.Tools.Services;
using AIStudio.Tools.ToolCallingSystem;
using AIStudio.Tools.ToolCallingSystem.ToolCallingImplementations.CalculationResults;
using AIStudio.Tools.ToolCallingSystem.ToolCallingImplementations.Mathematics;

using Microsoft.Extensions.Logging.Abstractions;

namespace AIStudio.Tests.Tools.Mathematics;

/// <summary>
/// Checks when linear_algebra lets the runtime compute with floating-point numbers, and what the model reads about it.
/// </summary>
/// <remarks>
/// The test runtime answers with prepared numbers. The runtime itself tests the computation, see runtime/linear-algebra.
/// </remarks>
[TestFixture]
public sealed class NumericalLinearAlgebraToolTests
{
    private static readonly MathComputationService SERVICE = new(NullLogger<MathComputationService>.Instance);

    private FakeRuntime runtime = null!;

    private RustService rustService = null!;

    private TemporaryResultPlace place = null!;

    private LinearAlgebraTool tool = null!;

    [SetUp]
    public void Prepare()
    {
        this.runtime = new(string.Empty);
        this.rustService = new(this.runtime);
        this.rustService.SetLogger(NullLogger<RustService>.Instance);
        this.place = new();
        this.tool = new(SERVICE, this.rustService, null!, NullLogger<LinearAlgebraTool>.Instance);
    }

    [TearDown]
    public void CleanUp()
    {
        this.place.Dispose();
        this.rustService.Dispose();
        this.runtime.Dispose();
    }

    [TestCase(20, "1/3")]
    [TestCase(10, "sqrt(2)")]
    [TestCase(15, "sqrt(4)")]
    public async Task AMatrixWithinTheLimitsIsComputedExactly(int size, string entry)
    {
        var result = await this.RunAsync("eigenvalues", Diagonal(size, entry));

        using (Assert.EnterMultipleScope())
        {
            Assert.That(this.runtime.ComputedMatrices, Is.Empty);
            Assert.That(result.ContainsKey("approximate"), Is.False);
            Assert.That(result["eigenvalues"]!.AsArray(), Has.Count.EqualTo(1));
            Assert.That(result["eigenvalues"]![0]!["multiplicity"]!.GetValue<int>(), Is.EqualTo(size));
        }
    }

    [Test]
    public async Task ALargerMatrixIsComputedNumerically()
    {
        this.Answer([..Enumerable.Range(1, 21).Select(number => number / 7.0)], [..Enumerable.Repeat(1e-15, 21)]);
        var result = await this.RunAsync("eigenvalues", Diagonal(21, "0.5"));

        using (Assert.EnterMultipleScope())
        {
            Assert.That(this.runtime.ComputedMatrices.Single(), Does.StartWith("""{"operation":"Eigenvalues","matrix":{"rows":21,"columns":21,"real":[0.5,0,0,""").And.EndsWith(""""with_vectors":false}""""));
            Assert.That(result.Select(property => property.Key), Is.EqualTo(new[] { "operation", "row_count", "column_count", "approximate", "eigenvalues", "verification" }));
            Assert.That(result["eigenvalues"]!["decimals"]!.AsArray(), Has.Count.EqualTo(21));
            Assert.That(result["eigenvalues"]!["decimals"]![0]!.GetValue<string>(), Is.EqualTo("0.14285714285714"), "The 15th digit is not certain.");
            Assert.That(result["eigenvalues"]!["digits"]!.GetValue<int>(), Is.EqualTo(15));
            Assert.That(result["eigenvalues"]!["error"]!.GetValue<string>(), Is.EqualTo("6e-15"));
            Assert.That(result["verification"]!.GetValue<string>(), Is.EqualTo("passed"));
            Assert.That(this.place.Store.FindResults(), Is.Empty, "The model can copy 21 numbers.");
        }
    }

    /// <summary>
    /// Between the limits for fractions and for roots, the entries decide.
    /// </summary>
    [Test]
    public async Task RootsMakeAMatrixOfMediumSizeNumerical()
    {
        this.Answer([..Enumerable.Repeat(1.0, 15)], [..Enumerable.Repeat(1e-15, 15)]);
        var result = await this.RunAsync("eigenvalues", Diagonal(15, "sqrt(2)"));

        using (Assert.EnterMultipleScope())
        {
            Assert.That(this.runtime.ComputedMatrices.Single(), Does.Contain("\"real\":[1.4142135623730951,0,"));
            Assert.That(result["approximate"]!.GetValue<bool>(), Is.True);
        }
    }

    [TestCase(11, "The matrix has 11 rows and 11 columns, but the tool computes exactly with at most 10 rows and columns when an entry has variables.")]
    [TestCase(21, "Argument 'matrix, row 1, column 1' is 'x', but the tool computes numerically with this matrix, which takes numbers only. With variables, it computes exactly, with at most 10 rows and columns.")]
    public async Task VariablesHaveNoNumericalResult(int size, string expected)
    {
        Assert.That(await this.RefusalAsync("eigenvalues", Diagonal(size, "x")), Is.EqualTo(expected));
        Assert.That(this.runtime.ComputedMatrices, Is.Empty);
    }

    [TestCase(null, "The tool could not carry out the numerical computation because of an internal error.")]
    [TestCase("""{"success":true,"message":"","failure":"NOT_VERIFIED"}""", "The numerical result did not pass its check, so there is none which is right for certain.")]
    [TestCase("""{"success":true,"message":"","failure":"OUT_OF_RANGE"}""", "The numerical result has values above 1.8e308, the largest number the tool takes in a numerical computation.")]
    [TestCase("""{"success":true,"message":"","failure":"NONE"}""", "The numerical result did not pass its check, so there is none which is right for certain.")]
    public async Task WithoutAResultTheModelLearnsWhy(string? answer, string expected)
    {
        this.runtime.ComputedMatrix = answer;
        Assert.That(await this.RefusalAsync("eigenvectors", Diagonal(21, "2")), Is.EqualTo(expected));
    }

    [Test]
    public async Task EigenvectorsAreStoredNextToTheEigenvalues()
    {
        this.Answer([..Enumerable.Range(1, 30).Select(number => (double)number)], [..Enumerable.Repeat(2e-13, 30)], withVectors: true);
        var result = await this.RunAsync("eigenvectors", Diagonal(30, "2"));
        var stored = this.place.Store.FindResults();

        using (Assert.EnterMultipleScope())
        {
            Assert.That(result["eigenvalues"]!["stored_result"]!.GetValue<string>(), Is.EqualTo("r1"));
            Assert.That(result["eigenvalues"]!["decimals"]![29]!.GetValue<string>(), Is.EqualTo("30.00"), "The model reads long results rounded.");
            Assert.That(result["eigenvalues"]!["digits"]!.GetValue<int>(), Is.EqualTo(4));
            Assert.That(result["eigenvectors"]!.ToJsonString(), Is.EqualTo("""{"stored_result":"r2","row_count":30,"column_count":30,"error":"7e-13"}"""), "900 entries are too many to read.");
            Assert.That(stored.Select(entry => (entry.Id, entry.Name, entry.Kind, entry.RowCount, entry.ColumnCount)), Is.EqualTo(new[] { ("r1", "eigenvalues", CalculationResultKind.VECTOR, 30, 1), ("r2", "eigenvectors", CalculationResultKind.MATRIX, 30, 30) }));
        }

        await using var reader = await this.place.Store.OpenAsync(stored[1], CancellationToken.None);
        var rows = await reader.ReadRowsAsync().ToListAsync();
        using (Assert.EnterMultipleScope())
        {
            Assert.That((reader.Header.Digits, reader.Header.Verification), Is.EqualTo(((int?)15, SymbolicVerification.PASSED)));
            Assert.That(reader.Header.Error, Is.EqualTo(7e-13).Within(1e-15));
            Assert.That(rows[1].Exact, Is.Null);
            Assert.That(rows[1].Decimals![..3], Is.EqualTo(new[] { "0", "1.000000000000", "0" }));
        }
    }

    [Test]
    public async Task AStoredNumericalResultSaysHowFarItIsOff()
    {
        this.Answer([..Enumerable.Range(1, 30).Select(number => number / 3.0)], [..Enumerable.Repeat(1e-9, 30)]);
        await this.RunAsync("eigenvalues", Diagonal(30, "2"));

        var readResult = new ReadResultTool(new(this.rustService, new(NullLogger<SettingsManager>.Instance, this.rustService), NullLogger<AIStudio.Tools.Security.PromptInjectionGuardService>.Instance, NullLoggerFactory.Instance));
        var answer = (JsonObject)(await readResult.ExecuteAsync(DescribedToolCall.Arguments("""{"id":"r1","find":"largest","value":"","from":1}"""), this.Context(readResult))).JsonContent!;
        using (Assert.EnterMultipleScope())
        {
            Assert.That(answer["entries"]![0]!.ToJsonString(), Is.EqualTo("""{"entry":30,"decimal":"10.00000000"}"""));
            Assert.That(answer["error"]!.GetValue<string>(), Is.EqualTo("6e-9"));
        }
    }

    [Test]
    public async Task WithTooManyEntriesTheModelReadsNone()
    {
        this.Answer([..Enumerable.Range(1, 401).Select(number => (double)number)], [..Enumerable.Repeat(1e-13, 401)]);
        var result = await this.RunAsync("eigenvalues", Diagonal(401, "1"));

        Assert.That(result["eigenvalues"]!.AsObject().Select(property => property.Key), Is.EqualTo(new[] { "stored_result", "error" }));
    }

    [Test]
    public async Task WithoutAStoreTheModelReadsAllDigitsOrWhyThereAreNone()
    {
        this.Answer([..Enumerable.Range(1, 40).Select(number => number / 3.0)], [..Enumerable.Repeat(1e-15, 40)], withVectors: true);
        var result = await this.RunAsync("eigenvectors", Diagonal(40, "2"), isStored: false);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(result["eigenvalues"]!["decimals"]![1]!.GetValue<string>(), Is.EqualTo("0.66666666666667"));
            Assert.That(result["eigenvectors"]!["decimals"]![1]![1]!.GetValue<string>(), Does.StartWith("1.0000"), "Most entries are 0, so 1,600 of them are short enough.");
            Assert.That(result.ContainsKey("issues"), Is.False);
        }

        this.Answer([..Enumerable.Range(1, 40).Select(number => number / 3.0)], [..Enumerable.Repeat(1e-15, 40)], withVectors: true, entry: 0.158);
        result = await this.RunAsync("eigenvectors", Diagonal(40, "2"), isStored: false);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(result["eigenvectors"]!.AsObject().ContainsKey("decimals"), Is.False);
            Assert.That(Issues(result), Is.EqualTo(new[] { "'eigenvectors' has no decimals, since they have more than 20,000 characters together. The tool returns such a result only as a stored one." }));
        }
    }

    [Test]
    public async Task WhatIsNotCertainIsSaid()
    {
        double[] values = [-1e-17, 1e-16, 1, 1, 2, 2, 2, ..Enumerable.Range(3, 14).Select(number => (double)number)];
        double?[] errors = [1e-15, 1e-15, ..Enumerable.Repeat<double?>(1e-14, 18), null];
        this.Answer(values, errors, "[[2,3],[4,5,6]]", withVectors: true, vectorErrors: [1e-15, 0.5, null, null, null, null, null, ..Enumerable.Repeat<double?>(1e-14, 14)]);
        var result = await this.RunAsync("eigenvectors", Diagonal(21, "1"));

        using (Assert.EnterMultipleScope())
        {
            Assert.That(result["eigenvalues"]!["decimals"]![0]!.GetValue<string>(), Is.EqualTo("0"));
            Assert.That(result["eigenvalues"]!["decimals"]![20], Is.Null);
            Assert.That(Issues(result), Is.EqualTo(new[]
            {
                "Nothing is certain about eigenvalue 21, so its decimal is missing.",
                "Not even the first digit of eigenvalues 1, 2 is certain, so they stand as 0. The true value may be 0, or as small as the error.",
                "Some eigenvalues differ by no more than their errors, so each of these groups may be a single eigenvalue which occurs several times: 3, 4; 5, 6, 7.",
                "The eigenvectors of such a group are not certain one by one. Only the space which they span together is, and some of them can be nearly the same when there are fewer independent eigenvectors than eigenvalues.",
                "No digit is certain in the eigenvector of eigenvalue 2: changing the entries of the matrix as little as rounding does leads to others.",
            }));
        }
    }

    [Test]
    public async Task AnIssueNamesTenValuesAtMost()
    {
        this.Answer([..Enumerable.Repeat(0.0, 25)], [..Enumerable.Repeat(1e-15, 25)], $"[[{string.Join(',', Enumerable.Range(0, 25))}]]");
        var result = await this.RunAsync("eigenvalues", Diagonal(25, "0"));

        Assert.That(Issues(result)[0], Does.StartWith("Not even the first digit of eigenvalues 1, 2, 3, 4, 5, 6, 7, 8, 9, 10, and 15 more is certain"));
    }

    [Test]
    public async Task OnlyFormulasOfALargeMatrixHaveTheLimitOfASmallOne()
    {
        this.Answer([..Enumerable.Repeat(1.0, 100)], [..Enumerable.Repeat(1e-15, 100)]);
        var formulas = string.Join(',', Enumerable.Range(0, 21).Select(row => $"[{string.Join(',', Enumerable.Range(0, 21).Select(column => $"\"sqrt({row}.{column}{new string('1', 40)})\""))}]"));

        using (Assert.EnterMultipleScope())
        {
            Assert.That((await this.RunAsync("eigenvalues", Dense(100, "0.12345678"))).ContainsKey("eigenvalues"), Is.True, "100,000 characters of decimals are fine.");
            Assert.That(() => this.RunAsync("eigenvalues", Dense(150, "0.12345678")), Throws.ArgumentException.With.Message.EqualTo("All entries and coefficients together have 225,000 characters, but at most 200,000 are read."));
            Assert.That(() => this.RunAsync("eigenvalues", $"[{formulas}]"), Throws.ArgumentException.With.Message.Matches("^The entries of the matrix which are neither decimals nor fractions of integers have 22,[0-9]{3} characters together, equal ones counted once, but at most 20,000 are read.$"));
        }
    }

    [Test]
    public async Task TheConfirmationShowsTheSizeOfALargeMatrix()
    {
        var description = await this.tool.DescribeCallAsync(DescribedToolCall.Arguments(Json("eigenvectors", Diagonal(30, "0.25"))), DescribedToolCall.Context(calculationResults: this.place.Store));

        Assert.That(DescribedToolCall.Show(description), Is.EqualTo($"The AI wants to calculate the eigenvectors of a matrix with [30] rows and [30] columns, whose first row is '[0.25{string.Concat(Enumerable.Repeat(", 0", 29))}]'."));
    }

    private static string Json(string operation, string matrix) => $$"""{"operation":"{{operation}}","vectors":[],"matrix":{{matrix}}}""";

    private static string Diagonal(int size, string entry) => $"[{string.Join(',', Enumerable.Range(0, size).Select(row => $"[{string.Join(',', Enumerable.Range(0, size).Select(column => row == column ? $"\"{entry}\"" : "\"0\""))}]"))}]";

    private static string Dense(int size, string entry) => $"[{string.Join(',', Enumerable.Repeat($"[{string.Join(',', Enumerable.Repeat($"\"{entry}\"", size))}]", size))}]";

    private static string[] Issues(JsonObject result) => [..result["issues"]?.AsArray().Select(issue => issue!.GetValue<string>()) ?? []];

    /// <summary>
    /// Prepares the answer of the runtime. The eigenvectors are those of a diagonal matrix, unless every entry gets the same value.
    /// </summary>
    private void Answer(double[] values, double?[] errors, string groups = "[]", bool withVectors = false, double?[]? vectorErrors = null, double? entry = null)
    {
        var size = values.Length;
        var vectors = Enumerable.Range(0, size * size).Select(position => entry ?? (position % (size + 1) == 0 ? 1.0 : 0.0));
        this.runtime.ComputedMatrix = $$"""
                                        {"success":true,"message":"","failure":"NONE","eigenvalues":{"real":[{{List(values)}}],"imaginary":[{{List(Enumerable.Repeat(0.0, size))}}],"errors":[{{ListOrNull(errors)}}],"groups":{{groups}},
                                        "vectors":{{(withVectors ? $$"""{"rows":{{size}},"columns":{{size}},"real":[{{List(vectors)}}],"imaginary":[{{List(Enumerable.Repeat(0.0, size * size))}}]}""" : "null")}},"vector_errors":[{{ListOrNull(vectorErrors ?? errors)}}]} }
                                        """;

        static string List(IEnumerable<double> numbers) => string.Join(',', numbers.Select(number => number.ToString("R", CultureInfo.InvariantCulture)));

        static string ListOrNull(IEnumerable<double?> numbers) => string.Join(',', numbers.Select(number => number?.ToString("R", CultureInfo.InvariantCulture) ?? "null"));
    }

    private ToolExecutionContext Context(IToolImplementation implementation, bool isStored = true) => new()
    {
        Definition = implementation.GetDefinition(),
        ChatThread = new ChatThread(),
        Provider = new NoProvider(),
        SettingsManager = new(NullLogger<SettingsManager>.Instance, this.rustService),
        SettingsValues = new Dictionary<string, string>(StringComparer.Ordinal),
        ToolCallId = "call-1",
        CalculationResults = isStored ? this.place.Store : null,
    };

    private async Task<JsonObject> RunAsync(string operation, string matrix, bool isStored = true)
    {
        var result = await this.tool.ExecuteAsync(DescribedToolCall.Arguments(Json(operation, matrix)), this.Context(this.tool, isStored));
        this.place.Results.AddRange(result.StoredResults);
        return (JsonObject)result.JsonContent!;
    }

    private async Task<string> RefusalAsync(string operation, string matrix) => (await Assert.ThrowsAsync<MathComputationException>(() => this.RunAsync(operation, matrix)))!.Message;
}