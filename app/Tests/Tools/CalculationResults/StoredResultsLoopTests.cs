using System.Globalization;
using System.Runtime.CompilerServices;
using System.Text.Json.Nodes;

using AIStudio.Chat;
using AIStudio.Provider;
using AIStudio.Tests.Tools.ToolCalling;
using AIStudio.Tools.Mathematics;
using AIStudio.Tools.Security;
using AIStudio.Tools.Services;
using AIStudio.Tools.ToolCallingSystem;
using AIStudio.Tools.ToolCallingSystem.Harness;
using AIStudio.Tools.ToolCallingSystem.ToolCallingImplementations.CalculationResults;
using AIStudio.Tools.ToolCallingSystem.ToolCallingImplementations.Mathematics;

using Microsoft.Extensions.Logging.Abstractions;

namespace AIStudio.Tests.Tools.CalculationResults;

/// <summary>
/// Checks whole answers in which the AI stores a long result, computes with it, and looks into it.
/// </summary>
[TestFixture]
[NonParallelizable]
public sealed class StoredResultsLoopTests : ToolRegistryTestBase
{
    private const string LINEAR_ALGEBRA = ToolSelectionRules.LINEAR_ALGEBRA_TOOL_ID;
    private const string READ_RESULT = ToolSelectionRules.READ_RESULT_TOOL_ID;
    private const string SHOW_RESULT = ToolSelectionRules.SHOW_RESULT_TOOL_ID;
    private const string SHOW_FIRST = """{"ids": ["r1"]}""";
    private const string SQUARED_LENGTH = """{"operation": "dot", "vectors": [["r1"], ["r1"]]}""";
    private const string LARGEST = """{"id": "r1", "find": "largest", "value": "", "from": 1}""";

    private static readonly MathComputationService SERVICE = new(NullLogger<MathComputationService>.Instance);

    private static readonly string LONG_VECTOR = $$"""{"operation": "scale_vector", "vectors": [[{{string.Join(',', Enumerable.Range(1, 30).Select(number => string.Create(CultureInfo.InvariantCulture, $"\"sqrt({number})\"")))}}]], "coefficients": ["1"]}""";

    private FakeRuntime runtime = null!;

    private RustService filteringService = null!;

    [SetUp]
    public void Prepare()
    {
        this.runtime = new FakeRuntime("nothing suspicious");
        this.filteringService = new RustService(this.runtime);
    }

    [TearDown]
    public void CleanUp()
    {
        this.filteringService.Dispose();
        this.runtime.Dispose();
    }

    [Test]
    public async Task TheNextCallOfTheSameAnswerComputesWithTheStoredResult()
    {
        var chat = NewChat(AIStudio.Tools.Components.CHAT);

        var results = await this.AnswerAsync(chat, new(LINEAR_ALGEBRA, LONG_VECTOR), new(LINEAR_ALGEBRA, SQUARED_LENGTH), new(READ_RESULT, LARGEST));

        using (Assert.EnterMultipleScope())
        {
            Assert.That(results[0]["stored_result"]!.GetValue<string>(), Is.EqualTo("r1"));
            Assert.That(results[1]["result"]!.GetValue<string>(), Is.EqualTo("465"));
            Assert.That(results[2]["entries"]![0]!.ToJsonString(), Is.EqualTo("""{"entry":30,"exact":"sqrt(30)","decimal":"5.47722557505166"}"""));
            Assert.That(chat.FindCalculationResults().Select(result => result.Id), Is.EqualTo(new[] { "r1" }));
        }
    }

    [Test]
    public async Task ALaterAnswerFindsTheResultAndCountsOn()
    {
        var chat = NewChat(AIStudio.Tools.Components.CHAT);
        await this.AnswerAsync(chat, new Call(LINEAR_ALGEBRA, LONG_VECTOR));

        var results = await this.AnswerAsync(chat, new(READ_RESULT, LARGEST), new(LINEAR_ALGEBRA, LONG_VECTOR));

        using (Assert.EnterMultipleScope())
        {
            Assert.That(results[0]["id"]!.GetValue<string>(), Is.EqualTo("r1"));
            Assert.That(results[1]["stored_result"]!.GetValue<string>(), Is.EqualTo("r2"));
        }
    }

    [Test]
    public async Task AResultWhichALaterAnswerShowsAgainOutlivesTheFirstOne()
    {
        var chat = NewChat(AIStudio.Tools.Components.CHAT);
        await this.AnswerAsync(chat, new Call(LINEAR_ALGEBRA, LONG_VECTOR));

        var results = await this.AnswerAsync(chat, new(LINEAR_ALGEBRA, LONG_VECTOR), new(SHOW_RESULT, SHOW_FIRST));

        var laterAnswer = (ContentText)chat.Blocks[^1].Content!;
        using (Assert.EnterMultipleScope())
        {
            Assert.That(results[1].ToJsonString(), Is.EqualTo("""{"shown_with_your_answer":["r1 (vector with 30 entries)"]}"""));
            Assert.That(laterAnswer.FindStoredResults().Select(result => result.Id), Is.EqualTo(new[] { "r2", "r1" }), "The user finds both below the answer.");
            Assert.That(laterAnswer.FindStoredResults("call-1").Select(result => result.Id), Is.EqualTo(new[] { "r1" }), "Also at the call which shows it.");
        }

        chat.Remove(chat.Blocks[0].Content!);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(chat.FindCalculationResults().Select(result => result.Id), Is.EqualTo(new[] { "r1", "r2" }), "The oldest first.");
            Assert.That((await this.AnswerAsync(chat, new Call(READ_RESULT, LARGEST)))[0]["id"]!.GetValue<string>(), Is.EqualTo("r1"));
        }
    }

    [Test]
    public async Task AResultOfTheSameAnswerIsShownOnlyOnce()
    {
        var chat = NewChat(AIStudio.Tools.Components.CHAT);

        await this.AnswerAsync(chat, new(LINEAR_ALGEBRA, LONG_VECTOR), new(SHOW_RESULT, SHOW_FIRST));

        Assert.That(((ContentText)chat.Blocks[^1].Content!).StoredResults.Select(result => result.ToolCallId), Is.EqualTo(new[] { "call-0" }), "It stays with the call which stored it.");
    }

    [Test]
    public async Task AnAssistantStoresNothingAndGetsAllDigits()
    {
        var chat = NewChat(AIStudio.Tools.Components.TRANSLATION_ASSISTANT);

        var results = await this.AnswerAsync(chat, new Call(LINEAR_ALGEBRA, LONG_VECTOR));

        using (Assert.EnterMultipleScope())
        {
            Assert.That(results[0].ContainsKey("stored_result"), Is.False);
            Assert.That(results[0]["decimals"]![1]!.GetValue<string>(), Is.EqualTo("1.4142135623731"));
            Assert.That(chat.FindCalculationResults(), Is.Empty);
        }
    }

    private static ChatThread NewChat(AIStudio.Tools.Components component) => new() { ChatId = Guid.NewGuid(), RuntimeComponent = component };

    /// <summary>
    /// Lets the AI write the next answer of a chat, with one call in each round.
    /// </summary>
    /// <param name="chat">The chat.</param>
    /// <param name="calls">The calls in their order.</param>
    /// <returns>What the model read about each of them.</returns>
    private async Task<IReadOnlyList<JsonObject>> AnswerAsync(ChatThread chat, params Call[] calls)
    {
        var guardService = new PromptInjectionGuardService(this.filteringService, this.SettingsManager, NullLogger<PromptInjectionGuardService>.Instance, NullLoggerFactory.Instance);
        var answer = new ContentText();
        chat.Blocks.Add(new() { ContentType = ContentType.TEXT, Role = ChatRole.AI, Content = answer });

        var adapter = new ScriptedAdapter(calls);
        var context = new ToolCallingLoopContext
        {
            ChatThread = chat,
            Offer = OfferOf(new LinearAlgebraTool(SERVICE, null!, guardService, NullLogger<LinearAlgebraTool>.Instance), new ReadResultTool(guardService), new ShowResultTool()),
            ToolExecutor = this.CreateToolExecutor(),
            Provider = new NoProvider(),
            CurrentAssistantContent = answer,
            ProviderInstanceName = "Test provider",
            ProviderType = LLMProviders.NONE,
            ModelId = "test-model",
            ToolApproval = ToolApprovalPolicy.DEFAULT,
        };

        await foreach (var _ in new ToolCallingLoop(NullLogger<ToolCallingLoop>.Instance).RunAsync(adapter, context))
        {
        }

        return [..adapter.RecordedResults.Select(result => JsonNode.Parse(result)!.AsObject())];
    }

    private sealed record Call(string ToolId, string ArgumentsJson);

    /// <summary>
    /// A model which makes one call per round, and then answers.
    /// </summary>
    private sealed class ScriptedAdapter(Call[] calls) : IToolCallingProviderAdapter
    {
        private int round;

        /// <summary>
        /// The results of the calls, in their order.
        /// </summary>
        public List<string> RecordedResults { get; } = [];

        /// <inheritdoc />
        public IReadOnlyList<string> RecordedRequestTexts => [];

        /// <inheritdoc />
        public async IAsyncEnumerable<ToolCallingStreamEvent> ExecuteRoundAsync(string? finalResponseInstruction, bool mayCallTools, [EnumeratorCancellation] CancellationToken token = default)
        {
            await Task.Yield();
            IReadOnlyList<ToolCallingRequestedCall> requested = this.round < calls.Length ? [new($"call-{this.round}", calls[this.round].ToolId, calls[this.round].ArgumentsJson, true)] : [];
            this.round++;
            yield return ToolCallingStreamEvent.RoundCompleted(new ToolCallingRound(requested.Count is 0 ? "Here is the answer." : string.Empty, requested, []));
        }

        /// <inheritdoc />
        public void RecordAssistantTurn()
        {
        }

        /// <inheritdoc />
        public void RecordToolResult(string callId, string content, bool isError = false) => this.RecordedResults.Add(content);

        /// <inheritdoc />
        public void RecordLoadedTools(string callId, string content, IReadOnlyList<RunnableTool> loadedTools) => this.RecordedResults.Add(content);
    }
}