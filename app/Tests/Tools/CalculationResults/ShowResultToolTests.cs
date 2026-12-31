using System.Text.Json.Nodes;

using AIStudio.Chat;
using AIStudio.Provider;
using AIStudio.Tests.Tools.ToolCalling;
using AIStudio.Tools.CalculationResults;
using AIStudio.Tools.Mathematics;
using AIStudio.Tools.ToolCallingSystem;
using AIStudio.Tools.ToolCallingSystem.ToolCallingImplementations.CalculationResults;

namespace AIStudio.Tests.Tools.CalculationResults;

/// <summary>
/// Checks which stored results show_result puts below an answer, what it refuses, and when it offers itself.
/// </summary>
[TestFixture]
public sealed class ShowResultToolTests
{
    private readonly ShowResultTool tool = new();

    private TemporaryResultPlace place = null!;

    [SetUp]
    public void Prepare() => this.place = new();

    [TearDown]
    public void CleanUp() => this.place.Dispose();

    [Test]
    public async Task TheAnswerGetsTheReferencesUnderTheCallWhichShowsThem()
    {
        await this.AddVectorsAsync(3);

        var result = await this.ShowAsync("r3", "r1", "r3");

        using (Assert.EnterMultipleScope())
        {
            Assert.That(result.JsonContent!.ToJsonString(), Is.EqualTo("""{"shown_with_your_answer":["r3 (vector with 2 entries)","r1 (vector with 2 entries)"]}"""), "Each of them once, and none of its values.");
            Assert.That(result.StoredResults, Is.EqualTo(new[] { this.place.Results[2] with { ToolCallId = "call-9" }, this.place.Results[0] with { ToolCallId = "call-9" } }));
        }
    }

    [TestCase("r7", "A value of argument 'ids' is 'r7', the ID of a stored result which does not exist. The stored results of this conversation: r1 (vector with 2 entries).")]
    [TestCase("../r1", "Every value of argument 'ids' must be the ID of a stored result, such as r1, but one was '../r1'. The stored results of this conversation: r1 (vector with 2 entries).")]
    public async Task AWrongIdIsRefused(string id, string message)
    {
        await this.AddVectorsAsync(1);

        Assert.That(await this.RefusalAsync("r1", id), Is.EqualTo(message));
    }

    [Test]
    public async Task AResultWithoutItsFileIsRefusedBeforeTheUserIsAsked()
    {
        await this.AddVectorsAsync(2);
        File.Delete(this.place.PathOf("r2"));

        Assert.That(await this.RefusalAsync("r1", "r2"), Does.StartWith("The stored result r2 (vector with 2 entries) is no longer available, since its file is missing."), "None of them is shown then.");
    }

    [Test]
    public async Task WithoutAStoreThereIsNothingToShow() =>
        Assert.That(await DescribedToolCall.RefusalBeforehandAndInTheRun<ArgumentException>(this.tool, Arguments("r1"), DescribedToolCall.Context()), Does.EndWith("This conversation has no stored results."));

    [Test]
    public async Task TheUserReadsWhichResultsTheAIWantsToShow()
    {
        await this.AddVectorsAsync(2);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(await this.DescribeAsync("r1"), Is.EqualTo("The AI wants to show the stored result '[r1]' below its answer."));
            Assert.That(await this.DescribeAsync("r1", "r2"), Is.EqualTo("The AI wants to show these stored results below its answer: [r1], [r2]."));
        }
    }

    [TestCase(false, false, false)]
    [TestCase(true, false, true)]
    [TestCase(false, true, true)]
    public async Task ItOffersItselfWhereResultsAreOrMayCome(bool hasResult, bool offersLinearAlgebra, bool isOffered)
    {
        var chat = new ChatThread();
        if (hasResult)
            chat.KeptCalculationResults = [new() { Id = "r1" }];

        var definition = this.tool.GetDefinition();
        var function = await this.tool.ResolveFunctionAsync(definition, new()
        {
            Provider = AIStudio.Settings.Provider.NONE,
            Component = AIStudio.Tools.Components.CHAT,
            ProviderConfidence = ConfidenceLevel.HIGH,
            ChatThread = chat,
            CandidateToolIds = new HashSet<string>(StringComparer.Ordinal) { offersLinearAlgebra ? ToolSelectionRules.LINEAR_ALGEBRA_TOOL_ID : ToolSelectionRules.CALCULATE_TOOL_ID },
        });

        Assert.That(function, isOffered ? Is.SameAs(definition.Function) : Is.Null);
    }

    [TestCase(true)]
    [TestCase(false)]
    public async Task ItNamesTheOtherWayToAFileOnlyWhenTheModelHasIt(bool offersCreateTable)
    {
        var definition = this.tool.GetDefinition();
        var instructions = await this.tool.ResolveSystemPromptInstructionsAsync(definition, new()
        {
            Provider = AIStudio.Settings.Provider.NONE,
            Component = AIStudio.Tools.Components.CHAT,
            ProviderConfidence = ConfidenceLevel.HIGH,
            ChatThread = new ChatThread(),
            CandidateToolIds = new HashSet<string>(StringComparer.Ordinal) { offersCreateTable ? ToolSelectionRules.CREATE_TABLE_TOOL_ID : ToolSelectionRules.CALCULATE_TOOL_ID },
        });

        using (Assert.EnterMultipleScope())
        {
            Assert.That(instructions, Does.StartWith(definition.SystemPromptInstructions));
            Assert.That(instructions, offersCreateTable ? Does.Contain("`create_table`") : Does.Not.Contain("`create_table`"));
        }
    }

    private async Task AddVectorsAsync(int count)
    {
        for (var number = 0; number < count; number++)
            await this.place.AddAsync(new("call-1", ToolSelectionRules.LINEAR_ALGEBRA_TOOL_ID, "scale_vector", "result", CalculationResultKind.VECTOR, 2, 1, 15, null, SymbolicVerification.PROVED, [new() { Exact = ["1"], Decimals = ["1"] }, new() { Exact = ["2"], Decimals = ["2"] }]));
    }

    private ToolCallDescriptionContext Context() => DescribedToolCall.Context(calculationResults: this.place.Store);

    private Task<string> RefusalAsync(params string[] ids) => DescribedToolCall.RefusalBeforehandAndInTheRun<ArgumentException>(this.tool, Arguments(ids), this.Context());

    private Task<ToolExecutionResult> ShowAsync(params string[] ids) => this.tool.ExecuteAsync(DescribedToolCall.Arguments(Arguments(ids)), new()
    {
        Definition = this.tool.GetDefinition(),
        ChatThread = new ChatThread(),
        Provider = new NoProvider(),
        SettingsManager = null!,
        SettingsValues = new Dictionary<string, string>(StringComparer.Ordinal),
        CalculationResults = this.place.Store,
        ToolCallId = "call-9",
    });

    private async Task<string> DescribeAsync(params string[] ids) => DescribedToolCall.Show(await this.tool.DescribeCallAsync(DescribedToolCall.Arguments(Arguments(ids)), this.Context()));

    private static string Arguments(params string[] ids) => new JsonObject { ["ids"] = new JsonArray([..ids.Select(id => JsonValue.Create(id))]) }.ToJsonString();
}