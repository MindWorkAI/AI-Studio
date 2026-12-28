using System.Globalization;
using System.Text.Json;
using System.Text.Json.Nodes;

using AIStudio.Chat;
using AIStudio.Provider;
using AIStudio.Settings;
using AIStudio.Tests.Tools.CalculationResults;
using AIStudio.Tools.CalculationResults;
using AIStudio.Tools.Mathematics;
using AIStudio.Tools.ToolCallingSystem;
using AIStudio.Tools.ToolCallingSystem.ToolCallingImplementations.Mathematics;

using Microsoft.Extensions.Logging.Abstractions;

namespace AIStudio.Tests.Tools.Mathematics;

/// <summary>
/// Checks linear_algebra from the arguments of a model to the result it reads. VectorAlgebraTests cover the computations.
/// </summary>
[TestFixture]
public sealed class LinearAlgebraToolTests
{
    private static readonly MathComputationService SERVICE = new(NullLogger<MathComputationService>.Instance);

    private static readonly LinearAlgebraTool TOOL = new(SERVICE, null!, NullLogger<LinearAlgebraTool>.Instance);

    private static JsonElement Arguments(string json)
    {
        using var document = JsonDocument.Parse(json);
        return document.RootElement.Clone();
    }

    private static Task<ToolExecutionResult> Run(string json, CalculationResultStore? store = null) => TOOL.ExecuteAsync(Arguments(json), new ToolExecutionContext
    {
        Definition = TOOL.GetDefinition(),
        ChatThread = new ChatThread(),
        Provider = new NoProvider(),
        SettingsManager = new SettingsManager(NullLogger<SettingsManager>.Instance, null!),
        SettingsValues = new Dictionary<string, string>(StringComparer.Ordinal),
        ToolCallId = "call-1",
        CalculationResults = store,
    });

    private static async Task<JsonObject> Execute(string json) => (JsonObject)(await Run(json)).JsonContent!;

    private static string Text(JsonObject json, string property) => json[property]!.GetValue<string>();

    private static IEnumerable<string> Texts(JsonObject json, string property) => json[property]?.AsArray().Select(value => value!.GetValue<string>()) ?? [];

    private static string RequestRefusal(string json) => Assert.Throws<ArgumentException>(() => LinearAlgebraTool.ReadRequest(Arguments(json)))!.Message;

    private static async Task<string> Refusal(string json) => (await Assert.ThrowsAsync<MathComputationException>(() => Execute(json)))!.Message;

    private static string Entries(int count, string entry = "\"1\"") => $"[{string.Join(',', Enumerable.Repeat(entry, count))}]";

    [Test]
    public async Task GivesTheAngleBetweenTwoVectors()
    {
        var result = await Execute("""{"operation": "angle", "vectors": [["1", "2", "3"], [4, 5, 6]], "coefficients": null, "norm_type": null}""");
        using (Assert.EnterMultipleScope())
        {
            Assert.That(result.Select(property => property.Key), Is.EqualTo(new[] { "operation", "vectors", "result", "result_latex", "decimal", "digits", "degrees", "verification" }));
            Assert.That(Text(result, "operation"), Is.EqualTo("angle"));
            Assert.That(Texts(result, "vectors"), Is.EqualTo(new[] { "[1, 2, 3]", "[4, 5, 6]" }));
            Assert.That(Text(result, "result"), Is.EqualTo("arccos(16/77 * sqrt(22))"));
            Assert.That(Text(result, "decimal"), Is.EqualTo("0.225726128552734"));
            Assert.That(result["digits"]!.GetValue<int>(), Is.EqualTo(15));
            Assert.That(Text(result, "degrees"), Is.EqualTo("12.9331544918991"));
            Assert.That(Text(result, "verification"), Is.EqualTo("passed"));
        }
    }

    [Test]
    public async Task GivesARightAngleInExactDegrees()
    {
        var result = await Execute("""{"operation": "angle", "vectors": [["1", "0"], ["0", "2"]]}""");
        using (Assert.EnterMultipleScope())
        {
            Assert.That(Text(result, "result"), Is.EqualTo("pi / 2"));
            Assert.That(Text(result, "degrees_exact"), Is.EqualTo("90"));
        }
    }

    [Test]
    public async Task NormalizesAVectorWithADecimalForEachEntry()
    {
        var result = await Execute("""{"operation": "normalize", "vectors": [["1", "2", "3"]]}""");
        using (Assert.EnterMultipleScope())
        {
            Assert.That(Text(result, "result"), Does.StartWith("[").And.Contain("sqrt(14)"));
            Assert.That(Text(result, "result_latex"), Does.Contain(@"\begin{bmatrix}").And.Contain(@"\sqrt{14}"));
            Assert.That(Texts(result, "decimals"), Is.EqualTo(new[] { "0.267261241912424", "0.534522483824849", "0.801783725737273" }));
            Assert.That(result.ContainsKey("decimal"), Is.False);
        }
    }

    [Test]
    public async Task GivesACrossProductOfVariablesWithoutDecimals()
    {
        var result = await Execute("""{"operation": "cross", "vectors": [["a", "b", "c"], ["x", "y", "z"]]}""");
        using (Assert.EnterMultipleScope())
        {
            Assert.That(Text(result, "result"), Is.EqualTo("[b * z - c * y, c * x - a * z, a * y - b * x]"));
            Assert.That(Text(result, "verification"), Is.EqualTo("proved"));
            Assert.That(result.ContainsKey("decimals"), Is.False);
            Assert.That(result.ContainsKey("digits"), Is.False);
            Assert.That(result.ContainsKey("issues"), Is.False);
        }
    }

    [Test]
    public async Task GivesACrossProductWithRoots()
    {
        var result = await Execute("""{"operation": "cross", "vectors": [["sqrt(2)", "0", "1"], ["0", "sqrt(3)", "x"]]}""");
        using (Assert.EnterMultipleScope())
        {
            Assert.That(Text(result, "result"), Is.EqualTo("[-sqrt(3), -sqrt(2) * x, sqrt(6)]"));
            Assert.That(Text(result, "result_latex"), Is.EqualTo(@"\begin{bmatrix}-\sqrt{3} \\ -\sqrt{2} \cdot x \\ \sqrt{6}\end{bmatrix}"));
            Assert.That(Text(result, "verification"), Is.EqualTo("passed"), "No proof covers roots, so the right angles are checked with numbers.");
        }
    }

    [TestCase("""{"operation": "add_vectors", "vectors": [["1", "1", "0"], ["1/3", 0.1, "2"], ["1", "1", "1"]]}""", "[7/3, 21/10, 3]")]
    [TestCase("""{"operation": "subtract_vectors", "vectors": [["5", "1"], ["3", "4"]]}""", "[2, -3]")]
    [TestCase("""{"operation": "scale_vector", "vectors": [["2", "-4"]], "coefficients": ["1/2"]}""", "[1, -2]")]
    [TestCase("""{"operation": "linear_combination", "vectors": [["1", "0"], ["1", "1"]], "coefficients": ["2", "-1"]}""", "[1, -1]")]
    [TestCase("""{"operation": "dot", "vectors": [["1", "2", "3"], ["4", "5", "6"]]}""", "32")]
    [TestCase("""{"operation": "norm", "vectors": [["3", "-4"]]}""", "5")]
    [TestCase("""{"operation": "norm", "vectors": [["3", "-4"]], "norm_type": "manhattan"}""", "7")]
    [TestCase("""{"operation": "norm", "vectors": [["3", "-4"]], "norm_type": "maximum"}""", "4")]
    [TestCase("""{"operation": "distance", "vectors": [["1", "1"], ["4", "5"]]}""", "5")]
    [TestCase("""{"operation": "distance", "vectors": [["1", "1"], ["4", "5"]], "norm_type": "manhattan"}""", "7")]
    [TestCase("""{"operation": "project", "vectors": [["2", "3"], ["4", "0"]]}""", "[2, 0]")]
    public async Task EveryOperationTakesTheVectorsInTheirOrder(string arguments, string expected)
    {
        var result = await Execute(arguments);
        using (Assert.EnterMultipleScope())
        {
            Assert.That(Text(result, "result"), Is.EqualTo(expected));
            Assert.That(Text(result, "verification"), Is.EqualTo("proved"));
        }
    }

    [Test]
    public async Task ShowsTheCoefficientsAndTheNormItUsed()
    {
        var scaled = await Execute("""{"operation": "scale_vector", "vectors": [["x", "1"]], "coefficients": [2]}""");
        var length = await Execute("""{"operation": "norm", "vectors": [["1", "1"]]}""");
        using (Assert.EnterMultipleScope())
        {
            Assert.That(Texts(scaled, "coefficients"), Is.EqualTo(new[] { "2" }));
            Assert.That(scaled.ContainsKey("norm_type"), Is.False);
            Assert.That(Text(length, "norm_type"), Is.EqualTo("euclidean"));
            Assert.That(length.ContainsKey("coefficients"), Is.False);
        }
    }

    [Test]
    public async Task SaysWhereAResultHoldsAndWhatTheVariablesStandFor()
    {
        var result = await Execute("""{"operation": "normalize", "vectors": [["a", "b"]]}""");
        using (Assert.EnterMultipleScope())
        {
            Assert.That(Text(result, "condition"), Is.EqualTo("not (a = 0 and b = 0)"));
            Assert.That(Texts(result, "issues"), Does.Contain("The variables stand for real numbers."));
        }
    }

    [TestCase("add_vectors", "[2 + i, 0]")]
    [TestCase("subtract_vectors", "[i, 2]")]
    public async Task ComplexEntriesAreTakenWhereNoLengthMatters(string operation, string expected)
    {
        var result = await Execute($$"""{"operation": "{{operation}}", "vectors": [["1 + i", "1"], ["1", "-1"]]}""");
        using (Assert.EnterMultipleScope())
        {
            Assert.That(Text(result, "result"), Is.EqualTo(expected));
            Assert.That(Text(result, "verification"), Is.EqualTo("proved").Or.EqualTo("passed"));
        }
    }

    [TestCase("dot")]
    [TestCase("distance")]
    [TestCase("angle")]
    [TestCase("project")]
    public async Task ComplexEntriesAreRefusedWhereALengthMatters(string operation)
    {
        Assert.That(await Refusal($$"""{"operation": "{{operation}}", "vectors": [["1", "2"], ["x", "2*i"]]}"""), Is.EqualTo($"Entry 2 of vector 2 is '2 * i', which is not real, but the operation '{operation}' takes real numbers only. For complex ones, a dot product is defined in two ways, with and without conjugation, and lengths, distances, angles, and projections depend on it."));
    }

    [TestCase("norm")]
    [TestCase("normalize")]
    public async Task ComplexEntriesOfASingleVectorAreRefusedAsWell(string operation)
    {
        Assert.That(await Refusal($$"""{"operation": "{{operation}}", "vectors": [["sqrt(-2) * x", "2"]]}"""), Does.StartWith("Entry 1 of vector 1 is ").And.Contain($"the operation '{operation}' takes real numbers only"));
    }

    [Test]
    public async Task TellsATinyImaginaryPartFromRounding()
    {
        using (Assert.EnterMultipleScope())
        {
            Assert.That(await Refusal("""{"operation": "dot", "vectors": [["sqrt(2) + i/10^30", "1"], ["1", "1"]]}"""), Does.StartWith("Entry 1 of vector 1 is ").And.Contain("which is not real"));
            Assert.That(await Refusal("""{"operation": "norm", "vectors": [["1", "1 + i/10^30"]]}"""), Does.StartWith("Entry 2 of vector 1 is ").And.Contain("which is not real"));
            Assert.That(Text(await Execute("""{"operation": "dot", "vectors": [["e^(i*pi) + 1", "2"], ["1", "3"]]}"""), "result"), Is.EqualTo("6"));
        }
    }

    [TestCase("""{"operation": "add_vectors", "vectors": [["1", "2"], ["3", "2x"]]}""", "Argument 'vectors, entry 2 of vector 2' ")]
    [TestCase("""{"operation": "scale_vector", "vectors": [["1"]], "coefficients": ["x = 1"]}""", "Argument 'coefficients, entry 1' ")]
    [TestCase("""{"operation": "norm", "vectors": [["1", ""]]}""", "Argument 'vectors, entry 2 of vector 1' is empty.")]
    public async Task ARefusalNamesTheEntry(string arguments, string expected)
    {
        Assert.That(await Refusal(arguments), Does.StartWith(expected));
    }

    [TestCase("""{"operation": "transpose", "vectors": [["1"]]}""", "Argument 'operation' must be one of add_vectors, subtract_vectors, scale_vector, linear_combination, dot, cross, norm, normalize, distance, angle, project, but was \"transpose\".")]
    [TestCase("""{"operation": "norm"}""", "Missing required argument 'vectors'.")]
    [TestCase("""{"operation": "norm", "vectors": []}""", "The operation 'norm' takes exactly one vector, but argument 'vectors' has 0.")]
    [TestCase("""{"operation": "norm", "vectors": [["1"], ["2"]]}""", "The operation 'norm' takes exactly one vector, but argument 'vectors' has 2.")]
    [TestCase("""{"operation": "add_vectors", "vectors": [["1"]]}""", "The operation 'add_vectors' takes at least two vectors, but argument 'vectors' has 1.")]
    [TestCase("""{"operation": "linear_combination", "vectors": [], "coefficients": []}""", "The operation 'linear_combination' takes at least one vector, but argument 'vectors' has 0.")]
    [TestCase("""{"operation": "dot", "vectors": [["1"], ["1"], ["1"]]}""", "The operation 'dot' takes exactly two vectors, but argument 'vectors' has 3.")]
    [TestCase("""{"operation": "dot", "vectors": [["1", "2"], ["1"]]}""", "All vectors must have the same number of entries, but vector 1 has 2 and vector 2 has 1.")]
    [TestCase("""{"operation": "dot", "vectors": [["1"], []]}""", "Vector 2 has no entries.")]
    [TestCase("""{"operation": "cross", "vectors": [["1", "2"], ["3", "4"]]}""", "A cross product takes vectors with exactly 3 entries, but vector 1 has 2.")]
    [TestCase("""{"operation": "scale_vector", "vectors": [["1"]]}""", "Argument 'coefficients' is required for the operation 'scale_vector': it names the numbers the vectors are multiplied by.")]
    [TestCase("""{"operation": "scale_vector", "vectors": [["1"]], "coefficients": ["1", "2"]}""", "The operation 'scale_vector' takes one coefficient for each vector, but argument 'coefficients' has 2 and argument 'vectors' has 1.")]
    [TestCase("""{"operation": "linear_combination", "vectors": [["1"], ["2"]], "coefficients": ["1"]}""", "The operation 'linear_combination' takes one coefficient for each vector, but argument 'coefficients' has 1 and argument 'vectors' has 2.")]
    [TestCase("""{"operation": "dot", "vectors": [["1"], ["2"]], "coefficients": ["1"]}""", "Argument 'coefficients' is not used by the operation 'dot'. Leave it out.")]
    [TestCase("""{"operation": "normalize", "vectors": [["1"]], "norm_type": "maximum"}""", "Argument 'norm_type' is not used by the operation 'normalize'. Leave it out.")]
    [TestCase("""{"operation": "norm", "vectors": [["1"]], "norm_type": "l2"}""", "Argument 'norm_type' must be one of euclidean, manhattan, maximum, but was \"l2\". Leave it out for the usual length, and for any operation but norm and distance.")]
    public void RefusesVectorsWhichDoNotFitTheOperation(string arguments, string expected)
    {
        Assert.That(RequestRefusal(arguments), Is.EqualTo(expected));
    }

    [Test]
    public void RefusesMoreThanOneCallTakes()
    {
        var longVector = Entries(MathLimits.MAX_VECTOR_LENGTH + 1);
        var manyVectors = Entries(MathLimits.MAX_VECTORS + 1, "[\"1\"]");
        var longEntry = new string('1', (MathLimits.MAX_VECTOR_INPUT_LENGTH / MathLimits.MAX_VECTOR_LENGTH) + 1);
        using (Assert.EnterMultipleScope())
        {
            Assert.That(RequestRefusal($$"""{"operation": "norm", "vectors": [{{longVector}}]}"""), Is.EqualTo("Vector 1 has 101 entries, but a vector has at most 100."));
            Assert.That(RequestRefusal($$"""{"operation": "add_vectors", "vectors": {{manyVectors}}}"""), Is.EqualTo("Argument 'vectors' has 21 vectors, but one call takes at most 20."));
            Assert.That(RequestRefusal($$"""{"operation": "norm", "vectors": [{{Entries(MathLimits.MAX_VECTOR_LENGTH, $"\"{longEntry}\"")}}]}"""), Is.EqualTo("All entries and coefficients together have 20,100 characters, but at most 20,000 are read."));
        }
    }

    [Test]
    public async Task ALargeVectorIsComputedOrRefusedBeforeItTakesLong()
    {
        var numbers = string.Join(',', Enumerable.Range(1, 100).Select(number => string.Create(CultureInfo.InvariantCulture, $"\"{number}/7\"")));
        var variables = string.Join(',', Enumerable.Range(1, 100).Select(number => string.Create(CultureInfo.InvariantCulture, $"\"x_{number}\"")));
        var normalized = await Execute($$"""{"operation": "normalize", "vectors": [[{{numbers}}]]}""");
        using (Assert.EnterMultipleScope())
        {
            Assert.That(Texts(normalized, "decimals"), Has.Exactly(100).Items);
            Assert.That(Text(normalized, "verification"), Is.EqualTo("passed"));
            Assert.That(await Refusal($$"""{"operation": "normalize", "vectors": [[{{variables}}]]}"""), Does.EndWith("but at most 5,000 are computed exactly."));
        }
    }

    [Test]
    public async Task ALongResultIsStoredAndComesBackRounded()
    {
        using var place = new TemporaryResultPlace();
        var entries = string.Join(',', Enumerable.Range(1, 26).Select(number => string.Create(CultureInfo.InvariantCulture, $"\"sqrt({number})\"")));

        var result = await Run($$"""{"operation": "scale_vector", "vectors": [[{{entries}}]], "coefficients": ["1/3"]}""", place.Store);

        var json = (JsonObject)result.JsonContent!;
        var stored = result.StoredResults.Single();
        await using var reader = await place.Store.OpenAsync(stored, CancellationToken.None);
        var rows = await reader.ReadRowsAsync().ToListAsync();
        using (Assert.EnterMultipleScope())
        {
            Assert.That(json.Select(property => property.Key), Is.EqualTo(new[] { "operation", "vectors", "coefficients", "stored_result", "decimals", "digits", "verification" }));
            Assert.That(Text(json, "stored_result"), Is.EqualTo("r1"));
            Assert.That(Texts(json, "decimals"), Has.Exactly(26).Items);
            Assert.That(Texts(json, "decimals").Take(4), Is.EqualTo(new[] { "0.3333", "0.4714", "0.5774", "0.6667" }));
            Assert.That(json["digits"]!.GetValue<int>(), Is.EqualTo(4));

            Assert.That(stored, Is.EqualTo(new StoredCalculationResult { Id = "r1", ToolCallId = "call-1", Name = "result", ToolId = "linear_algebra", Operation = "scale_vector", Kind = CalculationResultKind.VECTOR, RowCount = 26, ColumnCount = 1 }));
            Assert.That(reader.Header.Digits, Is.EqualTo(15));
            Assert.That(rows, Has.Count.EqualTo(26));
            Assert.That(rows[1].Exact, Is.EqualTo(new[] { "sqrt(2) / 3" }));
            Assert.That(rows[1].Decimals, Is.EqualTo(new[] { "0.471404520791032" }));
        }
    }

    [Test]
    public async Task AResultOfTheUsualLengthIsNotStored()
    {
        using var place = new TemporaryResultPlace();

        var result = await Run($$"""{"operation": "scale_vector", "vectors": [{{Entries(25, "\"1/3\"")}}], "coefficients": ["1"]}""", place.Store);

        var json = (JsonObject)result.JsonContent!;
        using (Assert.EnterMultipleScope())
        {
            Assert.That(result.StoredResults, Is.Empty);
            Assert.That(json.ContainsKey("stored_result"), Is.False);
            Assert.That(json.ContainsKey("result"), Is.True);
            Assert.That(Texts(json, "decimals"), Is.All.EqualTo("0.333333333333333"));
            Assert.That(File.Exists(place.PathOf("r1")), Is.False);
        }
    }

    [TestCase("123456789", "decimals", TestName = "ALongResultOfWholeNumbersKeepsAllDigits")]
    [TestCase("123456789*x", null, TestName = "ALongResultWithVariablesKeepsItsEntries")]
    public async Task ALongResultStaysExactWhereRoundingDoesNotHelp(string entry, string? decimals)
    {
        using var place = new TemporaryResultPlace();

        var result = await Run($$"""{"operation": "scale_vector", "vectors": [{{Entries(26, $"\"{entry}\"")}}], "coefficients": ["1"]}""", place.Store);

        var json = (JsonObject)result.JsonContent!;
        using (Assert.EnterMultipleScope())
        {
            Assert.That(Text(json, "stored_result"), Is.EqualTo("r1"));
            Assert.That(Text(json, "result"), Does.StartWith("[123456789"));
            Assert.That(json.ContainsKey("result_latex"), Is.True);
            Assert.That(json.ContainsKey("decimals"), Is.EqualTo(decimals is not null));
            Assert.That(Texts(json, "decimals"), Is.All.EqualTo("123456789"));
        }

        await using var reader = await place.Store.OpenAsync(result.StoredResults.Single(), CancellationToken.None);
        var row = await reader.ReadRowsAsync().FirstAsync();
        using (Assert.EnterMultipleScope())
        {
            Assert.That(reader.Header.Digits, Is.EqualTo(decimals is null ? null : 15));
            Assert.That(row.Decimals is null, Is.EqualTo(decimals is null));
        }
    }

    [Test]
    public async Task ALongResultKeepsItsConditionInTheFile()
    {
        using var place = new TemporaryResultPlace();

        var result = await Run($$"""{"operation": "normalize", "vectors": [["a", "b", {{Entries(24, "\"0\"")[1..^1]}}]]}""", place.Store);

        await using var reader = await place.Store.OpenAsync(result.StoredResults.Single(), CancellationToken.None);
        var condition = Text((JsonObject)result.JsonContent!, "condition");
        using (Assert.EnterMultipleScope())
        {
            Assert.That(condition, Is.EqualTo("not (a = 0 and b = 0)"));
            Assert.That(reader.Header.Condition, Is.EqualTo(condition));
        }
    }

    [Test]
    public async Task ALongResultWithoutAStoreKeepsAllDigits()
    {
        var json = await Execute($$"""{"operation": "scale_vector", "vectors": [{{Entries(26, "\"1/3\"")}}], "coefficients": ["1"]}""");
        using (Assert.EnterMultipleScope())
        {
            Assert.That(json.ContainsKey("stored_result"), Is.False);
            Assert.That(json.ContainsKey("result"), Is.True);
            Assert.That(Texts(json, "decimals"), Is.All.EqualTo("0.333333333333333"));
            Assert.That(json.ContainsKey("issues"), Is.False, "Where no chat keeps results, nobody expects an ID.");
        }
    }

    [Test]
    public async Task ALongResultWhichCannotBeStoredKeepsAllDigits()
    {
        using var place = new TemporaryResultPlace();
        place.LastNumber = ulong.MaxValue;

        var result = await Run($$"""{"operation": "scale_vector", "vectors": [{{Entries(26, "\"1/3\"")}}], "coefficients": ["1"]}""", place.Store);

        var json = (JsonObject)result.JsonContent!;
        using (Assert.EnterMultipleScope())
        {
            Assert.That(result.StoredResults, Is.Empty);
            Assert.That(json.ContainsKey("stored_result"), Is.False);
            Assert.That(Texts(json, "decimals"), Is.All.EqualTo("0.333333333333333"));
            Assert.That(json["digits"]!.GetValue<int>(), Is.EqualTo(15));
            Assert.That(Texts(json, "issues"), Is.EqualTo(new[] { "The result could not be stored, so no ID names it." }));
        }
    }
}