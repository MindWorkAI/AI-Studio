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
using AIStudio.Tools.ToolCallingSystem;
using AIStudio.Tools.ToolCallingSystem.ToolCallingImplementations.Mathematics;

using Microsoft.Extensions.Logging.Abstractions;

namespace AIStudio.Tests.Tools.Mathematics;

/// <summary>
/// Checks how linear_algebra computes with the results it stored before, and when it refuses to.
/// </summary>
[TestFixture]
public sealed class StoredVectorsInCalculationsTests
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
        this.tool = new(SERVICE, new(this.rustService, new(NullLogger<SettingsManager>.Instance, this.rustService), NullLogger<PromptInjectionGuardService>.Instance, NullLoggerFactory.Instance), NullLogger<LinearAlgebraTool>.Instance);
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
        await File.WriteAllTextAsync(this.place.PathOf("r4"), (await File.ReadAllTextAsync(this.place.PathOf("r4"))).Replace("\"kind\": \"vector\"", "\"kind\": \"table\"", StringComparison.Ordinal));

        using (Assert.EnterMultipleScope())
        {
            Assert.That(await this.RefusalAsync("""[["r1"]]"""), Does.StartWith("The stored result r1 (vector with 2 entries) is no longer available, since its file is missing. The stored results of this conversation: r1 "));
            Assert.That(await this.RefusalAsync("""[["r2"]]"""), Does.StartWith("The stored result r2 (vector with 2 entries) cannot be read, since its file is damaged. "));
            Assert.That(await this.RefusalAsync("""[["r3"]]"""), Does.StartWith("The stored result r3 (vector with 2 entries) comes from a newer version of AI Studio, whose files this version cannot read. "));
            Assert.That(await this.RefusalAsync("""[["r4"]]"""), Does.StartWith("The stored result r4 (vector with 2 entries) comes from a newer version of AI Studio, whose files this version cannot read. "));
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
        this.place.Results[0] = this.place.Results[0] with { KindName = "TABLE" };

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
            Assert.That(await this.RefusalAsync("""[["r1"]]"""), Is.EqualTo("The stored result r1 (vector with 1 entries) holds decimals only and no exact entries."));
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

    private static NewCalculationResult NewResult(string[] entries, string? condition = null, SymbolicVerification verification = SymbolicVerification.PROVED) => new("call-1", "linear_algebra", "scale_vector", "result", CalculationResultKind.VECTOR, entries.Length, 1, null, condition, verification, entries.Select(entry => new CalculationResultRow { Exact = [entry] }));

    private static IEnumerable<string> Texts(JsonObject json, string property) => json[property]!.AsArray().Select(value => value!.GetValue<string>());

    private ToolCallDescriptionContext Context() => DescribedToolCall.Context(calculationResults: this.place.Store);

    private Task<string> RefusalAsync(string vectors) => DescribedToolCall.RefusalBeforehandAndInTheRun<ArgumentException>(this.tool, $$"""{"operation": "{{(vectors.Contains("], [", StringComparison.Ordinal) ? "add_vectors" : "norm")}}", "vectors": {{vectors}}}""", this.Context());

    /// <summary>
    /// Runs a call, and remembers what it stored, as the loop of the tool calls does.
    /// </summary>
    private async Task<JsonObject> RunAsync(string argumentsJson)
    {
        var result = await this.tool.ExecuteAsync(DescribedToolCall.Arguments(argumentsJson), new()
        {
            Definition = this.tool.GetDefinition(),
            ChatThread = new ChatThread(),
            Provider = new NoProvider(),
            SettingsManager = new(NullLogger<SettingsManager>.Instance, this.rustService),
            SettingsValues = new Dictionary<string, string>(StringComparer.Ordinal),
            CalculationResults = this.place.Store,
        });

        this.place.Results.AddRange(result.StoredResults);
        return (JsonObject)result.JsonContent!;
    }
}