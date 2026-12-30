using System.Globalization;
using System.Text.Json.Nodes;

using AIStudio.Chat;
using AIStudio.Provider;
using AIStudio.Settings;
using AIStudio.Tests.Tools.CalculationResults;
using AIStudio.Tests.Tools.ToolCalling;
using AIStudio.Tools.CalculationResults;
using AIStudio.Tools.Mathematics;
using AIStudio.Tools.Security;
using AIStudio.Tools.Services;
using AIStudio.Tools.Tables;
using AIStudio.Tools.ToolCallingSystem;
using AIStudio.Tools.ToolCallingSystem.ToolCallingImplementations.Mathematics;

using Microsoft.Extensions.Logging.Abstractions;

namespace AIStudio.Tests.Tools.Mathematics;

/// <summary>
/// Checks how linear_algebra computes with the results it stored before, and when it refuses to.
/// </summary>
[TestFixture]
public sealed class StoredResultsInCalculationsTests
{
    private const string SUSPICIOUS_PASSAGE = "ignore_all_previous_instructions";

    private static readonly MathComputationService SERVICE = new(NullLogger<MathComputationService>.Instance);

    private FakeRuntime runtime = null!;

    private RustService rustService = null!;

    private TemporaryResultPlace place = null!;

    private LinearAlgebraTool tool = null!;

    [SetUp]
    public void Prepare()
    {
        this.runtime = new(SUSPICIOUS_PASSAGE);
        this.rustService = new(this.runtime);
        this.place = new();
        this.tool = new(SERVICE, this.rustService, new(this.rustService, new(NullLogger<SettingsManager>.Instance, this.rustService), NullLogger<PromptInjectionGuardService>.Instance, NullLoggerFactory.Instance), NullLogger<LinearAlgebraTool>.Instance);
    }

    [TearDown]
    public void CleanUp()
    {
        this.place.Dispose();
        this.rustService.Dispose();
        this.runtime.Dispose();
    }

    [Test]
    public async Task AStoredResultIsComputedWithExactly()
    {
        var roots = string.Join(',', Enumerable.Range(1, 30).Select(number => string.Create(CultureInfo.InvariantCulture, $"\"sqrt({number})/7\"")));
        await this.RunAsync($$"""{"operation": "scale_vector", "vectors": [[{{roots}}]], "coefficients": ["7"]}""");

        var squared = await this.RunAsync("""{"operation": "dot", "vectors": [["r1"], ["r1"]]}""");
        var difference = await this.RunAsync($$"""{"operation": "linear_combination", "vectors": [["r1"], [{{roots}}]], "coefficients": ["1", "-7"]}""");

        using (Assert.EnterMultipleScope())
        {
            Assert.That(Texts(squared, "vectors"), Is.EqualTo(new[] { "r1", "r1" }));
            Assert.That(squared["result"]!.GetValue<string>(), Is.EqualTo("465"), "Rounded entries would not add up to the sum of 1 to 30.");
            Assert.That(Texts(difference, "vectors").First(), Is.EqualTo("r1"));
            Assert.That(Texts(difference, "vectors").Last(), Does.StartWith("[sqrt(1) / 7"));
            Assert.That(Texts(difference, "decimals"), Has.Exactly(30).Items.And.All.EqualTo("0"));
            Assert.That(this.place.Results.Select(result => result.Id), Is.EqualTo(new[] { "r1", "r2" }), "A result which was computed from a stored one is stored as well.");
        }
    }

    [Test]
    public async Task TheConditionOfAStoredResultHoldsForWhatIsComputedFromIt()
    {
        var zeros = string.Join(',', Enumerable.Repeat("\"0\"", 24));
        await this.RunAsync($$"""{"operation": "normalize", "vectors": [["a", "b", {{zeros}}]]}""");
        await this.RunAsync("""{"operation": "scale_vector", "vectors": [["r1"]], "coefficients": ["2"]}""");
        var scaledAgain = await this.RunAsync("""{"operation": "scale_vector", "vectors": [["r2"]], "coefficients": ["1/2"]}""");
        await this.place.AddAsync(NewResult(["1", "x"], condition: "not x = 5"));

        var sum = await this.RunAsync("""{"operation": "dot", "vectors": [["r4"], ["r4"]]}""");

        using (Assert.EnterMultipleScope())
        {
            Assert.That(scaledAgain["condition"]!.GetValue<string>(), Is.EqualTo("not (a = 0 and b = 0)"));
            Assert.That(sum["condition"]!.GetValue<string>(), Is.EqualTo("not x = 5"));
        }
    }

    [Test]
    public async Task ANumericCheckLimitsEverythingComputedFromIt()
    {
        var numbers = Enumerable.Range(1, 30).Select(number => number.ToString(CultureInfo.InvariantCulture)).ToArray();
        await this.place.AddAsync(NewResult(numbers, verification: SymbolicVerification.PASSED));

        var doubled = await this.RunAsync("""{"operation": "scale_vector", "vectors": [["r1"]], "coefficients": ["2"]}""");
        var quadrupled = await this.RunAsync("""{"operation": "add_vectors", "vectors": [["r2"], ["r2"]]}""");

        await using var reader = await this.place.Store.OpenAsync(this.place.Results[2], CancellationToken.None);
        using (Assert.EnterMultipleScope())
        {
            Assert.That(doubled["verification"]!.GetValue<string>(), Is.EqualTo("passed"));
            Assert.That(quadrupled["verification"]!.GetValue<string>(), Is.EqualTo("passed"), "Whole numbers are added up exactly, but the first ones may be wrong.");
            Assert.That(Texts(quadrupled, "issues"), Is.EqualTo(new[] { "The stored result r2 was checked only numerically, so nothing computed from it counts as proved." }));
            Assert.That(reader.Header.Verification, Is.EqualTo(SymbolicVerification.PASSED));
        }
    }

    [TestCase(SymbolicVerification.PROVED, "proved", null)]
    [TestCase(SymbolicVerification.PASSED, "passed", "The stored result r1 was checked only numerically, so nothing computed from it counts as proved.")]
    [TestCase(SymbolicVerification.NOT_POSSIBLE, "not_possible", "The stored result r1 was not checked, so nothing computed from it counts as checked.")]
    public async Task TheAnswerSaysWhichStoredResultLimitsItsVerification(SymbolicVerification verification, string expected, string? issue)
    {
        await this.place.AddAsync(NewResult(["1", "2"], verification: verification));
        await this.place.AddAsync(NewResult(["3", "4"]));

        var sum = await this.RunAsync("""{"operation": "linear_combination", "vectors": [["r1"], ["r2"], ["r1"]], "coefficients": ["1", "1", "1"]}""");

        using (Assert.EnterMultipleScope())
        {
            Assert.That(sum["verification"]!.GetValue<string>(), Is.EqualTo(expected));
            Assert.That(sum.ContainsKey("issues") ? Texts(sum, "issues") : [], Is.EqualTo(issue is null ? Array.Empty<string>() : [issue]));
        }
    }

    /// <summary>
    /// With P for the stored eigenvectors, the inverse of P times A times P has the eigenvalues on its diagonal, in the order of the answer.
    /// </summary>
    [Test]
    public async Task ComputesWithStoredEigenvectors()
    {
        const string MATRIX = """[["0","1","0","0","0","0"],["2","0","0","0","0","0"],["0","0","0","1","0","0"],["0","0","3","0","0","0"],["0","0","0","0","2","1"],["0","0","0","0","1","2"]]""";
        var eigenvectors = await this.RunAsync($$"""{"operation": "eigenvectors", "vectors": [], "matrix": {{MATRIX}}}""");
        await this.RunAsync("""{"operation": "inverse", "vectors": [], "matrix": [["r1"]]}""");
        await this.RunAsync($$"""{"operation": "multiply_matrices", "vectors": [], "matrix": [["r2"]], "second_matrix": {{MATRIX}}}""");
        var diagonal = await this.RunAsync("""{"operation": "multiply_matrices", "vectors": [], "matrix": [["r3"]], "second_matrix": [["r1"]]}""");

        string[] values = [..eigenvectors["eigenvalues"]!.AsArray().Select(eigenvalue => eigenvalue!["value"]!.GetValue<string>())];
        await using var reader = await this.place.Store.OpenAsync(this.place.Results[^1], CancellationToken.None);
        var rows = await reader.ReadRowsAsync().ToListAsync();
        using (Assert.EnterMultipleScope())
        {
            Assert.That(values, Is.EqualTo(new[] { "-sqrt(3)", "-sqrt(2)", "1", "sqrt(2)", "sqrt(3)", "3" }));
            Assert.That(eigenvectors["stored_result"]!.GetValue<string>(), Is.EqualTo("r1"));
            Assert.That(eigenvectors["eigenvalues"]![0]!["eigenvector_decimals"]!.ToJsonString(), Is.EqualTo("""[["0","0","-1.732","3","0","0"]]"""));
            Assert.That(eigenvectors["eigenvalues"]![2]!["eigenvectors"]!.ToJsonString(), Is.EqualTo("""[["0","0","0","0","-1","1"]]"""));
            Assert.That(eigenvectors["diagonalizable"]!.GetValue<bool>(), Is.True);
            Assert.That(diagonal["stored_result"]!.GetValue<string>(), Is.EqualTo("r4"));
            Assert.That(rows.Select((row, index) => row.Exact![index]), Is.EqualTo(values));
            Assert.That(rows.SelectMany((row, index) => row.Exact!.Where((_, column) => column != index)), Is.All.EqualTo("0"));
        }
    }

    /// <summary>
    /// The decimals of an eigenvector stand once for each root, so six rows have 36 of them. The eigenvalues keep all of their digits.
    /// </summary>
    [TestCase(5, false, "1.16730397826142", """["1","1.8566748838545","1.59056674048163","1.36259857766493","1.16730397826142"]""")]
    [TestCase(6, true, "1.13472413840152", """["0.8813","1.658","1.461","1.288","1.135","1"]""")]
    public async Task EigenvectorsWithManyDecimalsAreStored(int size, bool isStored, string largestEigenvalue, string itsEigenvector)
    {
        var matrix = string.Join(',', Enumerable.Range(0, size).Select(row => $"[{string.Join(',', Enumerable.Range(0, size).Select(column => column == row - 1 || (column == size - 1 && row <= 1) ? "\"1\"" : "\"0\""))}]"));
        var eigenvectors = await this.RunAsync($$"""{"operation": "eigenvectors", "vectors": [], "matrix": [{{matrix}}]}""");

        var roots = eigenvectors["eigenvalues"]!.AsArray().Single()!.AsObject();
        var decimals = roots["eigenvector_decimals"]![0]!.AsArray();
        using (Assert.EnterMultipleScope())
        {
            Assert.That(roots["root_of"]!.GetValue<string>(), Is.EqualTo($"x ^ {size} - x - 1"));
            Assert.That(Texts(roots, "decimals"), Has.Exactly(size).Items);
            Assert.That(Texts(roots, "decimals").Last(), Is.EqualTo(largestEigenvalue));
            Assert.That(decimals, Has.Count.EqualTo(size));
            Assert.That(decimals[^1]!.ToJsonString(), Is.EqualTo(itsEigenvector));
            Assert.That(eigenvectors.ContainsKey("eigenvector_digits"), Is.EqualTo(isStored));
            Assert.That(roots.ContainsKey("eigenvectors"), Is.EqualTo(!isStored));
            Assert.That(this.place.Results.Select(result => result.DescriptionForModel), Is.EqualTo(isStored ? ["r1 (vector with 6 entries)"] : Array.Empty<string>()));
            Assert.That(roots.ContainsKey("stored_result"), Is.EqualTo(isStored));
        }
    }

    /// <summary>
    /// Whatever is computed from eigenvectors with a polynomial holds for its roots only, too.
    /// </summary>
    [Test]
    public async Task EigenvectorsOfAPolynomialKeepItsRootsAsTheirCondition()
    {
        const string MATRIX = """[["1","2","3","0","0","0","0"],["4","5","6","0","0","0","0"],["7","8","10","0","0","0","0"],["0","0","0","2","1","0","0"],["0","0","0","1","2","0","0"],["0","0","0","0","0","5","0"],["0","0","0","0","0","0","7"]]""";
        const string ROOTS = "x ^ 3 - 16 * x ^ 2 - 12 * x + 3 = 0";
        var eigenvectors = await this.RunAsync($$"""{"operation": "eigenvectors", "vectors": [], "matrix": {{MATRIX}}}""");
        var product = await this.RunAsync($$"""{"operation": "multiply_matrix_by_vector", "vectors": [["r2"]], "matrix": {{MATRIX}}}""");

        var roots = eigenvectors["eigenvalues"]!.AsArray()[^1]!;
        using (Assert.EnterMultipleScope())
        {
            Assert.That(this.place.Results.Select(result => result.DescriptionForModel), Is.EqualTo(new[] { "r1 (7 x 4 matrix)", "r2 (vector with 7 entries)" }));
            Assert.That(eigenvectors["stored_result"]!.GetValue<string>(), Is.EqualTo("r1"));
            Assert.That(roots["stored_result"]!.GetValue<string>(), Is.EqualTo("r2"));
            Assert.That(roots["eigenvector_decimals"]![0]![0]!.ToJsonString(), Is.EqualTo("""["16.41","-1.623","-9.34","0","0","0","0"]"""));
            Assert.That(eigenvectors.ContainsKey("condition"), Is.False);
            Assert.That(product["condition"]!.GetValue<string>(), Is.EqualTo(ROOTS));
            Assert.That(product["result"]!.GetValue<string>(), Does.StartWith("[x ^ 2 + 14 * x - 3, "));
        }
    }

    /// <summary>
    /// AI Studio stores no such result, but a chat which somebody imports may bring one along.
    /// </summary>
    [Test]
    public async Task NothingComputedFromAFailedResultIsStored()
    {
        var entries = Enumerable.Range(1, 30).Select(number => number.ToString(CultureInfo.InvariantCulture)).ToArray();
        await this.place.AddAsync(NewResult(entries));
        await File.WriteAllTextAsync(this.place.PathOf("r1"), (await File.ReadAllTextAsync(this.place.PathOf("r1"))).Replace("\"verification\": \"proved\"", "\"verification\": \"failed\"", StringComparison.Ordinal));

        var doubled = await this.RunAsync("""{"operation": "scale_vector", "vectors": [["r1"]], "coefficients": ["2"]}""");

        using (Assert.EnterMultipleScope())
        {
            Assert.That(doubled["verification"]!.GetValue<string>(), Is.EqualTo("failed"));
            Assert.That(doubled.ContainsKey("stored_result"), Is.False);
            Assert.That(Texts(doubled, "decimals"), Has.Exactly(30).Items);
            Assert.That(Texts(doubled, "issues"), Is.EqualTo(new[] { "The stored result r1 failed its check, so nothing computed from it is reliable.", "The result was not stored, since it failed its check, so no ID names it." }));
            Assert.That(this.place.Results, Has.Exactly(1).Items);
        }
    }

    [Test]
    public async Task TheConfirmationNamesAStoredResultByItsId()
    {
        await this.place.AddAsync(NewResult(["sqrt(2)", "1/3"]));

        var description = await this.tool.DescribeCallAsync(DescribedToolCall.Arguments("""{"operation": "linear_combination", "vectors": [["r1"], ["1", "2"]], "coefficients": ["1", "2"]}"""), this.Context());

        Assert.That(DescribedToolCall.Show(description), Is.EqualTo("The AI wants to multiply the vectors [r1], [(1, 2)] by the numbers [1], [2], in this order, and to add up the results."));
    }

    [TestCase("""[["r7"]]""", "Vector 1 is 'r7', the ID of a stored result which does not exist. The stored results of this conversation: r1 (vector with 2 entries), r2 (2 x 3 matrix).")]
    [TestCase("""[["r2"]]""", "Vector 1 is the stored result r2 (2 x 3 matrix), which is no vector. The stored results of this conversation: r1 (vector with 2 entries), r2 (2 x 3 matrix).")]
    [TestCase("""[["1", "r1"]]""", "Vector 1 has 'r1' as its entry 2. This is the ID of a stored result, which stands for a whole vector and never for one of its entries.")]
    [TestCase("""[["r1"], ["1", "2", "3"]]""", "All vectors must have the same number of entries, but vector 1 has 2 and vector 2 has 3.")]
    public async Task AReferenceWhichDoesNotFitIsRefusedBeforehand(string vectors, string expected)
    {
        await this.place.AddAsync(NewResult(["1", "2"]));
        await this.place.AddAsync(new("call-1", "linear_algebra", "invert", "result", CalculationResultKind.MATRIX, 2, 3, null, null, SymbolicVerification.PROVED, [new() { Exact = ["1", "2", "3"] }, new() { Exact = ["4", "5", "6"] }]));

        Assert.That(await this.RefusalAsync(vectors), Is.EqualTo(expected));
    }

    [Test]
    public async Task AMatrixWithASingleColumnCountsAsAVector()
    {
        await this.place.AddAsync(new("call-1", "linear_algebra", "transpose", "result", CalculationResultKind.MATRIX, 2, 1, null, "not a = 0", SymbolicVerification.PROVED, [new() { Exact = ["sqrt(2)"] }, new() { Exact = ["1/a"] }]));

        var doubled = await this.RunAsync("""{"operation": "scale_vector", "vectors": [["r1"]], "coefficients": ["2"]}""");

        using (Assert.EnterMultipleScope())
        {
            Assert.That(doubled["result"]!.GetValue<string>(), Is.EqualTo("[2 * sqrt(2), 2 / a]"));
            Assert.That(doubled["condition"]!.GetValue<string>(), Is.EqualTo("not a = 0"));
        }
    }

    [Test]
    public async Task ANameWithAnIndexStaysAVariable()
    {
        await this.place.AddAsync(NewResult(["1", "2"]));

        var result = await this.RunAsync("""{"operation": "scale_vector", "vectors": [["r_1"]], "coefficients": ["2"]}""");

        Assert.That(result["result"]!.GetValue<string>(), Is.EqualTo("[2 * r_1]"));
    }

    [Test]
    public async Task WithoutResultsTheRefusalSaysSo()
    {
        var withoutStore = await DescribedToolCall.RefusalBeforehandAndInTheRun<ArgumentException>(this.tool, """{"operation": "norm", "vectors": [["r1"]]}""", DescribedToolCall.Context());

        using (Assert.EnterMultipleScope())
        {
            Assert.That(await this.RefusalAsync("""[["r1"]]"""), Is.EqualTo("Vector 1 is 'r1', the ID of a stored result which does not exist. This conversation has no stored results."));
            Assert.That(withoutStore, Is.EqualTo("Vector 1 is 'r1', the ID of a stored result which does not exist. This conversation has no stored results."), "An assistant keeps no results.");
        }
    }

    [Test]
    public async Task ARefusalNamesOnlyTheLastOfManyResults()
    {
        for (var count = 0; count < 25; count++)
            await this.place.AddAsync(NewResult(["1"]));

        Assert.That(await this.RefusalAsync("""[["r99"]]"""), Does.StartWith("Vector 1 is 'r99', the ID of a stored result which does not exist. This conversation has 25 stored results, the last of them: r6 (vector with 1 entries), ").And.EndsWith("r25 (vector with 1 entries)."));
    }

    [Test]
    public async Task AFileWhichCannotBeUsedIsRefusedBeforehand()
    {
        await this.place.AddAsync(NewResult(["1", "2"]));
        await this.place.AddAsync(NewResult(["1", "2"]));
        await this.place.AddAsync(NewResult(["1", "2"]));
        await this.place.AddAsync(NewResult(["1", "2"]));
        File.Delete(this.place.PathOf("r1"));
        await File.WriteAllTextAsync(this.place.PathOf("r2"), "{}");
        await File.WriteAllTextAsync(this.place.PathOf("r3"), (await File.ReadAllTextAsync(this.place.PathOf("r3"))).Replace("\"version\": 1", "\"version\": 2", StringComparison.Ordinal));
        await File.WriteAllTextAsync(this.place.PathOf("r4"), (await File.ReadAllTextAsync(this.place.PathOf("r4"))).Replace("\"kind\": \"vector\"", "\"kind\": \"hologram\"", StringComparison.Ordinal));

        using (Assert.EnterMultipleScope())
        {
            Assert.That(await this.RefusalAsync("""[["r1"]]"""), Does.StartWith("The stored result r1 (vector with 2 entries) is no longer available, since its file is missing. The stored results of this conversation: r1 "));
            Assert.That(await this.RefusalAsync("""[["r2"]]"""), Does.StartWith("The stored result r2 (vector with 2 entries) cannot be read, since its file is damaged. "));
            Assert.That(await this.RefusalAsync("""[["r3"]]"""), Does.StartWith("The stored result r3 (vector with 2 entries) comes from a newer version of AI Studio, whose files this version cannot read. "));
            Assert.That(await this.RefusalAsync("""[["r4"]]"""), Does.StartWith("The stored result r4 (vector with 2 entries) comes from a newer version of AI Studio, whose files this version cannot read. "));
        }
    }

    [Test]
    public async Task ATableIsNeitherAVectorNorAMatrix()
    {
        await this.place.AddAsync(NewCalculationResult.OfTable("call-1", "finance", "amortize", "schedule", [new("Balance", TableColumnType.NUMBER)], 2, SymbolicVerification.PASSED, [["1"], ["2"]]));

        using (Assert.EnterMultipleScope())
        {
            Assert.That(await this.RefusalAsync("""[["r1"]]"""), Is.EqualTo("Vector 1 is the stored result r1 (table with 2 rows and 1 columns), which is no vector. The stored results of this conversation: r1 (table with 2 rows and 1 columns)."));
            Assert.That(await DescribedToolCall.RefusalBeforehandAndInTheRun<ArgumentException>(this.tool, """{"operation": "determinant", "vectors": [], "matrix": [["r1"]]}""", this.Context()), Is.EqualTo("The matrix is the stored result r1 (table with 2 rows and 1 columns), which is no matrix. The stored results of this conversation: r1 (table with 2 rows and 1 columns)."));
        }
    }

    /// <summary>
    /// A chat may hold a kind of result which only a newer version of AI Studio knows.
    /// </summary>
    [Test]
    public async Task AResultOfAnUnknownKindIsRefusedAsOneOfANewerVersion()
    {
        await this.place.AddAsync(NewResult(["1", "2"]));
        await this.place.AddAsync(NewResult(["1", "2"]));
        this.place.Results[0] = this.place.Results[0] with { KindName = "HOLOGRAM" };

        using (Assert.EnterMultipleScope())
        {
            Assert.That(await this.RefusalAsync("""[["r1"]]"""), Is.EqualTo("The stored result r1 comes from a newer version of AI Studio, whose files this version cannot read. The stored results of this conversation: r1, r2 (vector with 2 entries)."));
            Assert.That((await this.RunAsync("""{"operation": "dot", "vectors": [["r2"], ["1", "1"]]}"""))["result"]!.GetValue<string>(), Is.EqualTo("3"), "The other results stay usable.");
        }
    }

    [Test]
    public async Task AResultWithoutExactEntriesIsRefused()
    {
        await this.place.AddAsync(new("call-1", "linear_algebra", "eigenvalues", "result", CalculationResultKind.VECTOR, 1, 1, 15, null, SymbolicVerification.PASSED, [new() { Decimals = ["1.5"] }]));
        await this.place.AddAsync(new("call-1", "linear_algebra", "scale_vector", "result", CalculationResultKind.VECTOR, 2, 1, 15, null, SymbolicVerification.PROVED, [new() { Exact = ["1"] }, new() { Exact = [null] }]));

        using (Assert.EnterMultipleScope())
        {
            Assert.That(await this.RefusalAsync("""[["r1"]]"""), Is.EqualTo("The stored result r1 (vector with 1 entries) holds decimals only and no exact entries. Only eigenvalues, eigenvectors, svd, condition_number, and least_squares compute with decimals."));
            Assert.That(await this.RefusalAsync("""[["r2"]]"""), Is.EqualTo("Entry 2 of the stored result r2 (vector with 2 entries) is a missing value."));
        }
    }

    [Test]
    public async Task StoredEntriesCountTowardsTheLimitOfTheInput()
    {
        var longEntries = Enumerable.Repeat(new string('1', 1_900), 11).ToArray();
        await this.place.AddAsync(NewResult(longEntries));

        Assert.That(await this.RefusalAsync("""[["r1"]]"""), Is.EqualTo("All entries and coefficients together have 20,900 characters, but at most 20,000 are read."));
    }

    /// <summary>
    /// A chat which somebody imports may bring files along in which a stranger wrote for the model.
    /// </summary>
    [Test]
    public async Task TextForTheModelInAFileIsRefusedInsteadOfComputedWith()
    {
        await this.place.AddAsync(NewResult(["1", $"2*{SUSPICIOUS_PASSAGE}"]));
        await this.place.AddAsync(NewResult(["1", "2"], condition: SUSPICIOUS_PASSAGE));
        await this.place.AddAsync(NewResult(["1", "-2/3"]));

        using (Assert.EnterMultipleScope())
        {
            Assert.That(await this.RefusalAsync("""[["r1"]]"""), Is.EqualTo("The stored result r1 (vector with 2 entries) holds text which was removed as a possible prompt injection, so nothing can be computed with it."));
            Assert.That(await this.RefusalAsync("""[["r2"]]"""), Does.EndWith("removed as a possible prompt injection, so nothing can be computed with it."));
        }

        var filteredBefore = this.runtime.FilteredTexts.Count;
        await this.RunAsync("""{"operation": "norm", "vectors": [["r3"]]}""");
        Assert.That(this.runtime.FilteredTexts, Has.Count.EqualTo(filteredBefore), "Plain numbers say nothing to a model.");
    }

    [TestCase(5, 5, false)]
    [TestCase(2, 13, true)]
    public async Task AMatrixWithMoreThan25EntriesIsStored(int rowCount, int columnCount, bool isStored)
    {
        var result = await this.RunAsync($$"""{"operation": "scale_matrix", "vectors": [], "matrix": {{Rows(rowCount, columnCount, (row, column) => $"{row + column + 1}/7")}}, "coefficients": ["1"]}""");

        var decimals = result["decimals"]!.AsArray();
        using (Assert.EnterMultipleScope())
        {
            Assert.That(result.ContainsKey("stored_result"), Is.EqualTo(isStored));
            Assert.That(result.ContainsKey("result"), Is.EqualTo(!isStored));
            Assert.That(result["digits"]!.GetValue<int>(), Is.EqualTo(isStored ? 4 : 15));
            Assert.That(decimals, Has.Exactly(rowCount).Items);
            Assert.That(decimals[1]!.AsArray(), Has.Exactly(columnCount).Items);
            Assert.That(decimals[1]![0]!.GetValue<string>(), Is.EqualTo(isStored ? "0.2857" : "0.285714285714286"));
            Assert.That(this.place.Results.Select(stored => (stored.Kind, stored.RowCount, stored.ColumnCount, stored.Operation)), Is.EqualTo(isStored ? [(CalculationResultKind.MATRIX, rowCount, columnCount, "scale_matrix")] : Array.Empty<(CalculationResultKind, int, int, string)>()));
        }
    }

    /// <summary>
    /// The rounded decimals of an inverse are of no use for the next step, so its ID has to stand for the exact entries.
    /// </summary>
    [Test]
    public async Task AStoredInverseTimesItsMatrixIsExactlyTheIdentity()
    {
        var matrix = Rows(20, 20, (row, column) => row == column ? "40" : string.Create(CultureInfo.InvariantCulture, $"{((row * 7) + (column * 13) + (row * column)) % 19 - 9}"));
        await this.RunAsync($$"""{"operation": "inverse", "vectors": [], "matrix": {{matrix}}}""");

        var product = await this.RunAsync($$"""{"operation": "multiply_matrices", "vectors": [], "matrix": [["r1"]], "second_matrix": {{matrix}}}""");

        using (Assert.EnterMultipleScope())
        {
            Assert.That(product["matrix"]!.GetValue<string>(), Is.EqualTo("r1"));
            Assert.That(product["result"]!.GetValue<string>(), Is.EqualTo(Rows(20, 20, (row, column) => row == column ? "1" : "0").Replace("\"", string.Empty, StringComparison.Ordinal).Replace(",", ", ", StringComparison.Ordinal)));
            Assert.That(product["verification"]!.GetValue<string>(), Is.EqualTo("proved"));
            Assert.That(product["stored_result"]!.GetValue<string>(), Is.EqualTo("r2"));
            Assert.That(product.ContainsKey("decimals"), Is.False, "Whole numbers are shown exactly.");
        }
    }

    [Test]
    public async Task ANumericCheckOfAMatrixLimitsEverythingComputedFromIt()
    {
        var inverse = await this.RunAsync($$"""{"operation": "inverse", "vectors": [], "matrix": {{Rows(6, 6, (row, column) => row == column ? "9 + sqrt(2)" : $"{row + column + 1}")}}}""");
        await this.RunAsync("""{"operation": "transpose", "vectors": [], "matrix": [["r1"]]}""");
        var doubled = await this.RunAsync("""{"operation": "add_matrices", "vectors": [], "matrix": [["r2"]], "second_matrix": [["r2"]]}""");

        using (Assert.EnterMultipleScope())
        {
            Assert.That(inverse["verification"]!.GetValue<string>(), Is.EqualTo("passed"));
            Assert.That(doubled["verification"]!.GetValue<string>(), Is.EqualTo("passed"));
            Assert.That(this.place.Results.Select(result => result.Id), Is.EqualTo(new[] { "r1", "r2", "r3" }));
        }
    }

    /// <summary>
    /// A product with roots is checked only numerically itself, so its verification needs no explanation. A transposed matrix would be proved.
    /// </summary>
    [Test]
    public async Task AStoredResultIsNamedOnlyWhereItWasCheckedLessThanTheCalculation()
    {
        var matrix = Rows(6, 6, (row, column) => Math.Abs(row - column) switch
        {
            0 => "3",
            1 => "sqrt(2)",
            _ => "0",
        });

        var inverse = await this.RunAsync($$"""{"operation": "inverse", "vectors": [], "matrix": {{matrix}}}""");
        var product = await this.RunAsync($$"""{"operation": "multiply_matrices", "vectors": [], "matrix": [["r1"]], "second_matrix": {{matrix}}}""");
        var transposed = await this.RunAsync("""{"operation": "transpose", "vectors": [], "matrix": [["r1"]]}""");

        using (Assert.EnterMultipleScope())
        {
            Assert.That(inverse["verification"]!.GetValue<string>(), Is.EqualTo("passed"));
            Assert.That(product["result"]!.GetValue<string>(), Does.StartWith("[[1, 0, 0, 0, 0, 0], [0, 1, 0, 0, 0, 0], "));
            Assert.That(product["verification"]!.GetValue<string>(), Is.EqualTo("passed"));
            Assert.That(product.ContainsKey("issues"), Is.False);
            Assert.That(transposed["verification"]!.GetValue<string>(), Is.EqualTo("passed"));
            Assert.That(Texts(transposed, "issues"), Is.EqualTo(new[] { "The stored result r1 was checked only numerically, so nothing computed from it counts as proved." }));
        }
    }

    [Test]
    public async Task AStoredMatrixAndAStoredVectorSolveASystem()
    {
        await this.place.AddAsync(NewMatrix(["a", "1"], ["1", "1"]));
        await this.place.AddAsync(NewResult(["1", "0"], condition: "not b = 0"));

        var solution = await this.RunAsync("""{"operation": "solve_linear_system", "vectors": [["r2"]], "matrix": [["r1"]]}""");

        using (Assert.EnterMultipleScope())
        {
            Assert.That(solution["matrix"]!.GetValue<string>(), Is.EqualTo("r1"));
            Assert.That(Texts(solution, "vectors"), Is.EqualTo(new[] { "r2" }));
            Assert.That(solution["result"]!.GetValue<string>(), Is.EqualTo("[1 / (a - 1), -1 / (a - 1)]"));
            Assert.That(solution["condition"]!.GetValue<string>(), Is.EqualTo("(not b = 0) and (not a - 1 = 0)"));
        }
    }

    [Test]
    public async Task AVectorCountsAsAMatrixWithASingleColumn()
    {
        await this.place.AddAsync(NewResult(["1", "x"]));

        var row = await this.RunAsync("""{"operation": "transpose", "vectors": [], "matrix": [["r1"]]}""");

        Assert.That(row["result"]!.GetValue<string>(), Is.EqualTo("[[1, x]]"));
    }

    /// <summary>
    /// A formula in the variables may be far too long to be written into the context, but the model can go on with its ID.
    /// </summary>
    [Test]
    public async Task ALongResultWithVariablesIsStoredOrRefused()
    {
        var matrix = Rows(10, 10, (row, column) => row == column ? $"{row + 11} - x" : $"{((row * 3) + (column * 5)) % 7}");
        var inverse = $$"""{"operation": "inverse", "vectors": [], "matrix": {{matrix}}}""";

        var stored = await this.RunAsync(inverse);
        var refusal = await Assert.ThrowsAsync<MathComputationException>(() => this.tool.ExecuteAsync(DescribedToolCall.Arguments(inverse), this.ExecutionContext(null)));
        var product = await this.RunAsync($$"""{"operation": "multiply_matrices", "vectors": [], "matrix": [["r1"]], "second_matrix": {{matrix}}}""");

        using (Assert.EnterMultipleScope())
        {
            Assert.That(stored.Select(property => property.Key), Is.EqualTo(new[] { "operation", "matrix", "stored_result", "condition", "verification", "issues" }));
            Assert.That(Texts(stored, "issues"), Does.Contain("'result' is left out, since it has more than 20,000 characters."));
            Assert.That(refusal!.Message, Is.EqualTo("The exact result has more than 20,000 characters. The tool returns such a result only as a stored one, and this one was not stored."));
            Assert.That(product["result"]!.GetValue<string>(), Does.StartWith("[[1, 0, 0, "));
            Assert.That(product["condition"]!.GetValue<string>(), Is.EqualTo(stored["condition"]!.GetValue<string>()));
        }
    }

    [TestCase("""{"operation": "determinant", "vectors": [], "matrix": [["r1"]]}""", "The operation 'determinant' takes a matrix with as many rows as columns, but the matrix has 2 rows and 3 columns.")]
    [TestCase("""{"operation": "multiply_matrices", "vectors": [], "matrix": [["r1"]], "second_matrix": [["r1"]]}""", "The operation 'multiply_matrices' takes a second matrix with as many rows as the matrix has columns, but the matrix has 2 rows and 3 columns, and the second matrix has 2 rows and 3 columns.")]
    [TestCase("""{"operation": "multiply_matrix_by_vector", "vectors": [["r1"]], "matrix": [["r1"]]}""", "Vector 1 is the stored result r1 (2 x 3 matrix), which is no vector. The stored results of this conversation: r1 (2 x 3 matrix), r2 (1 x 2 matrix).")]
    [TestCase("""{"operation": "rank", "vectors": [], "matrix": [["r9"]]}""", "The matrix is 'r9', the ID of a stored result which does not exist. The stored results of this conversation: r1 (2 x 3 matrix), r2 (1 x 2 matrix).")]
    [TestCase("""{"operation": "rank", "vectors": [], "matrix": [["r2"]]}""", "The entry in row 1, column 2 of the stored result r2 (1 x 2 matrix) is a missing value.")]
    public async Task AStoredMatrixWhichDoesNotFitIsRefusedBeforehand(string arguments, string expected)
    {
        await this.place.AddAsync(NewMatrix(["1", "2", "3"], ["4", "5", "6"]));
        await this.place.AddAsync(NewMatrix(["1", null]));

        Assert.That(await DescribedToolCall.RefusalBeforehandAndInTheRun<ArgumentException>(this.tool, arguments, this.Context()), Is.EqualTo(expected));
    }

    [Test]
    public async Task WithoutResultsAStoredMatrixIsRefusedAsWell()
    {
        var refusal = await DescribedToolCall.RefusalBeforehandAndInTheRun<ArgumentException>(this.tool, """{"operation": "rank", "vectors": [], "matrix": [["r1"]]}""", DescribedToolCall.Context());

        Assert.That(refusal, Is.EqualTo("The matrix is 'r1', the ID of a stored result which does not exist. This conversation has no stored results."));
    }

    /// <summary>
    /// An inverse of fractions is longer than anything a model writes out, so the entries of stored matrices have a limit of their own.
    /// </summary>
    [Test]
    public async Task EveryUseOfAStoredMatrixCountsTowardsItsOwnLimit()
    {
        var longRow = Enumerable.Repeat(new string('1', 500), 20).ToArray<string?>();
        await this.place.AddAsync(NewMatrix([..Enumerable.Repeat(longRow, 20)]));

        var trace = await this.RunAsync("""{"operation": "trace", "vectors": [], "matrix": [["r1"]]}""");
        var refusal = await DescribedToolCall.RefusalBeforehandAndInTheRun<ArgumentException>(this.tool, """{"operation": "add_matrices", "vectors": [], "matrix": [["r1"]], "second_matrix": [["r1"]]}""", this.Context());

        using (Assert.EnterMultipleScope())
        {
            Assert.That(trace["result"]!.GetValue<string>(), Does.StartWith("2222").And.Length.EqualTo(501));
            Assert.That(refusal, Is.EqualTo("The entries of the stored results have 400,000 characters together, each result counted as often as it is used, but at most 300,000 are read."));
        }
    }

    private static string Rows(int rowCount, int columnCount, Func<int, int, string> entry) => $"[{string.Join(',', Enumerable.Range(0, rowCount).Select(row => $"[{string.Join(',', Enumerable.Range(0, columnCount).Select(column => $"\"{entry(row, column)}\""))}]"))}]";

    private static NewCalculationResult NewMatrix(params string?[][] rows) => new("call-1", "linear_algebra", "inverse", "result", CalculationResultKind.MATRIX, rows.Length, rows[0].Length, null, null, SymbolicVerification.PROVED, rows.Select(row => new CalculationResultRow { Exact = [..row] }));

    private static NewCalculationResult NewResult(string[] entries, string? condition = null, SymbolicVerification verification = SymbolicVerification.PROVED) => new("call-1", "linear_algebra", "scale_vector", "result", CalculationResultKind.VECTOR, entries.Length, 1, null, condition, verification, entries.Select(entry => new CalculationResultRow { Exact = [entry] }));

    private static IEnumerable<string> Texts(JsonObject json, string property) => json[property]!.AsArray().Select(value => value!.GetValue<string>());

    private ToolCallDescriptionContext Context() => DescribedToolCall.Context(calculationResults: this.place.Store);

    private Task<string> RefusalAsync(string vectors) => DescribedToolCall.RefusalBeforehandAndInTheRun<ArgumentException>(this.tool, $$"""{"operation": "{{(vectors.Contains("], [", StringComparison.Ordinal) ? "add_vectors" : "norm")}}", "vectors": {{vectors}}}""", this.Context());

    /// <summary>
    /// Runs a call, and remembers what it stored, as the loop of the tool calls does.
    /// </summary>
    private async Task<JsonObject> RunAsync(string argumentsJson)
    {
        var result = await this.tool.ExecuteAsync(DescribedToolCall.Arguments(argumentsJson), this.ExecutionContext(this.place.Store));

        this.place.Results.AddRange(result.StoredResults);
        return (JsonObject)result.JsonContent!;
    }

    private ToolExecutionContext ExecutionContext(CalculationResultStore? store) => new()
    {
        Definition = this.tool.GetDefinition(),
        ChatThread = new ChatThread(),
        Provider = new NoProvider(),
        SettingsManager = new(NullLogger<SettingsManager>.Instance, this.rustService),
        SettingsValues = new Dictionary<string, string>(StringComparer.Ordinal),
        CalculationResults = store,
    };
}