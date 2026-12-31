using System.Runtime.CompilerServices;
using System.Text.Json;

using AIStudio.Chat;
using AIStudio.Chat.Charts;
using AIStudio.Provider;
using AIStudio.Settings.DataModel;
using AIStudio.Tools;
using AIStudio.Tools.ToolCallingSystem;
using AIStudio.Tools.ToolCallingSystem.Harness;
using AIStudio.Tools.ToolCallingSystem.ToolCallingImplementations.Charts;
using AIStudio.Tools.ToolCallingSystem.ToolSearch;

using Microsoft.Extensions.Logging.Abstractions;

namespace AIStudio.Tests.Tools.ToolCalling.ToolSearch;

/// <summary>
/// Checks how an answer loads tools: by a search, and by calling a tool the model did not load before.
/// </summary>
/// <remarks>
/// The answers run through the tool calling loop, since most rules concern what the loop leaves out: such a call must
/// neither show up below the answer nor use up the limit, but it must not keep an answer going forever either.
/// </remarks>
[TestFixture]
[NonParallelizable]
public sealed class ToolLoadingCallsTests : ToolRegistryTestBase
{
    private const string SEARCH = ToolSelectionRules.SEARCH_TOOLS_TOOL_ID;
    private const string WEATHER = "get_weather";
    private const string TRAINS = "find_trains";
    private const string TRAVEL = "travel";
    private const string TRAVEL_RULES = "Name the time zone.";
    private const string WEATHER_RULES = "Ask for the city.";
    private const string TRAIN_RULES = "Ask for the station.";
    private const string RESULT = "It rains.";
    private const string ANSWER = "Here is the answer.";

    private static readonly ToolApprovalPolicy WITHOUT_QUESTIONS = ToolApprovalPolicy.DEFAULT with { Mode = ToolApprovalMode.NEVER_ASK };

    private int runs;

    [SetUp]
    public void ForgetRuns() => this.runs = 0;

    [Test]
    public async Task AFoundToolRunsFromTheNextRoundOn()
    {
        var run = await this.RunAsync([Search(WEATHER)], [Call(WEATHER)]);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(run.Adapter.Loaded, Is.EqualTo(new[] { WEATHER }));
            Assert.That(this.runs, Is.EqualTo(1));
            Assert.That(run.Adapter.Results[1], Is.EqualTo(RESULT));
            Assert.That(run.Thread.LoadedToolIds, Is.EqualTo(new[] { WEATHER }));
            Assert.That(run.Answer.ToolInvocations.Select(invocation => invocation.ToolId), Is.EqualTo(new[] { WEATHER }), "The user sees the tool they selected, and not how the model got to know it.");
            Assert.That(run.Answer.ToolInvocations[0].Order, Is.EqualTo(1));
            Assert.That(run.Text, Is.EqualTo(ANSWER));
        }
    }

    [Test]
    public async Task TheResultBringsTheInstructionsOfTheLoadedTools()
    {
        var run = await this.RunAsync([Search(WEATHER)], [Search(TRAINS)], [Search(WEATHER)]);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(run.Adapter.Results[0], Does.Contain($"`{WEATHER}`").And.Contain(WEATHER_RULES).And.Contain(TRAVEL_RULES).And.Not.Contain(TRAIN_RULES));
            Assert.That(run.Adapter.Results[1], Does.Contain($"`{TRAINS}`").And.Contain(TRAIN_RULES).And.Not.Contain(TRAVEL_RULES), "The rules of the collection came along with its first tool.");
            Assert.That(run.Adapter.Results[2], Does.Contain("Already loaded before").And.Contain($"`{WEATHER}`").And.Not.Contain(WEATHER_RULES));
            Assert.That(run.Adapter.Loaded, Is.EqualTo(new[] { WEATHER, TRAINS }));
        }
    }

    [Test]
    public async Task ASearchWithoutAMatchListsTheTools()
    {
        var run = await this.RunAsync([Search("xylophone")]);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(run.Adapter.Loaded, Is.Empty);
            Assert.That(run.Adapter.Results.Single(), Does.Contain($"`{WEATHER}`: Tells the weather.").And.Contain($"`{TRAINS}`: Finds trains."));
            Assert.That(run.Text, Is.EqualTo(ANSWER));
        }
    }

    [Test]
    public async Task ADirectCallLoadsTheToolWithoutRunningIt()
    {
        var run = await this.RunAsync([Call(WEATHER)], [Call(WEATHER)]);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(run.Adapter.Loaded, Is.EqualTo(new[] { WEATHER }));
            Assert.That(run.Adapter.Results[0], Does.StartWith("This call did not run").And.Contain(WEATHER_RULES));
            Assert.That(run.Adapter.Results[1], Is.EqualTo(RESULT));
            Assert.That(this.runs, Is.EqualTo(1));
            Assert.That(run.Answer.ToolInvocations, Has.Count.EqualTo(1));
        }
    }

    [Test]
    public async Task AnInvalidDirectCallLoadsTheToolAsWell()
    {
        // A small model knows the name only, so it writes arguments which are no JSON:
        var run = await this.RunAsync([Call(WEATHER) with { IsValid = false }], [Call(WEATHER)]);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(run.Adapter.Loaded, Is.EqualTo(new[] { WEATHER }));
            Assert.That(this.runs, Is.EqualTo(1));
        }
    }

    [Test]
    public async Task ACallNextToTheSearchDoesNotRun()
    {
        var run = await this.RunAsync([Search(WEATHER), Call(WEATHER)], [Call(WEATHER)]);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(run.Adapter.Results[1], Does.StartWith("This call did not run").And.Not.Contain(WEATHER_RULES), "The search told the rules right before.");
            Assert.That(this.runs, Is.EqualTo(1), "The model wrote the first call before it knew the parameters.");
            Assert.That(run.Adapter.Loaded, Is.EqualTo(new[] { WEATHER }));
        }
    }

    [Test]
    public async Task AnUnknownToolIsRefusedAsBefore()
    {
        var run = await this.RunAsync([Call("a_made_up_tool")]);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(run.Adapter.Loaded, Is.Empty);
            Assert.That(run.Answer.ToolInvocations.Single().Status, Is.EqualTo(ToolInvocationTraceStatus.BLOCKED));
        }
    }

    [Test]
    public async Task SearchesDoNotUseUpTheLimitOfToolCalls()
    {
        var run = await this.RunAsync(
        [
            ..Enumerable.Repeat<ToolCallingRequestedCall[]>([Search(WEATHER)], ToolSearchRules.MAX_SEARCHES),
            ..Enumerable.Repeat<ToolCallingRequestedCall[]>([Call(WEATHER)], ToolSelectionRules.MAX_TOOL_CALLS),
        ]);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(this.runs, Is.EqualTo(ToolSelectionRules.MAX_TOOL_CALLS));
            Assert.That(run.Text, Is.EqualTo(ANSWER));
        }
    }

    [Test]
    public async Task AModelWhichKeepsSearchingComesToAnEnd()
    {
        var run = await this.RunAsync([..Enumerable.Repeat<ToolCallingRequestedCall[]>([Search("xylophone")], 100)]);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(run.Adapter.Results.Take(ToolSearchRules.MAX_SEARCHES), Has.All.StartWith("No tool matches"));
            Assert.That(run.Adapter.Results[ToolSearchRules.MAX_SEARCHES], Does.StartWith("This search did not run"));
            Assert.That(run.Adapter.RequestedRounds, Is.EqualTo(ToolSearchRules.MAX_SEARCHES + ToolSelectionRules.MAX_TOOL_CALLS + 1));
            Assert.That(run.Answer.ToolInvocations, Is.Empty);
        }
    }

    [Test]
    public async Task AnInvalidSearchCountsAsASearch()
    {
        var invalidSearch = Search(WEATHER) with { IsValid = false };
        var run = await this.RunAsync([..Enumerable.Repeat<ToolCallingRequestedCall[]>([invalidSearch], ToolSearchRules.MAX_SEARCHES), [Search(WEATHER)]]);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(run.Adapter.Loaded, Is.Empty);
            Assert.That(run.Answer.ToolInvocations, Is.Empty);
            Assert.That(run.Adapter.Results[^1], Does.StartWith("This search did not run"));
        }
    }

    [Test]
    public async Task AToolKeptBackDuringTheAnswerIsNotLoaded()
    {
        var thread = new ChatThread();
        thread.RequireOutboundDataRestriction(new(OutboundDataRestriction.ONLY_CONFIGURED_SERVICES, OutboundDataOrigin.MAILBOX, "mailbox"));

        var run = await this.RunAsync(thread, WITHOUT_QUESTIONS, null, [Search($"{WEATHER}, {TRAINS}")], [Call(WEATHER)]);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(run.Adapter.Loaded, Is.EqualTo(new[] { TRAINS }), "Only the tool which sends nothing to an address the model chose.");
            Assert.That(run.Adapter.Results[0], Does.Contain($"Not available: `{WEATHER}`"));
            Assert.That(this.runs, Is.Zero);
            Assert.That(run.Answer.ToolInvocations.Single().Status, Is.EqualTo(ToolInvocationTraceStatus.BLOCKED), "The user learns that the call was refused, as without a search.");
        }
    }

    [Test]
    public async Task AFoundToolAsksForConfirmationAsUsual()
    {
        var questions = 0;
        var run = await this.RunAsync(new ChatThread { RuntimeAsksForToolApproval = true }, ToolApprovalPolicy.DEFAULT with { Mode = ToolApprovalMode.ASK_FOR_EVERY_TOOL }, answer =>
        {
            if (answer.PendingToolApproval is not { IsAnswered: false } request)
                return;

            questions++;
            request.Answer(ToolApprovalDecision.DECLINE);
        }, [Search(WEATHER)], [Call(WEATHER)]);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(questions, Is.EqualTo(1), "For the tool, but not for the search.");
            Assert.That(this.runs, Is.Zero);
            Assert.That(run.Answer.ToolInvocations.Single().Status, Is.EqualTo(ToolInvocationTraceStatus.DECLINED));
        }
    }

    [Test]
    public async Task CompanionsComeAlong()
    {
        var createTable = new TestTool(Definition(ToolSelectionRules.CREATE_TABLE_TOOL_ID));
        var calculate = new TestTool(Definition(ToolSelectionRules.CALCULATE_TOOL_ID));
        var createDocument = new TestTool(Definition(ToolSelectionRules.CREATE_DOCUMENT_TOOL_ID));
        var describeTemplate = new TestTool(Definition(ToolSelectionRules.DESCRIBE_DOCUMENT_TEMPLATE_TOOL_ID, activation: ToolActivation.CONTEXT));
        var linearAlgebra = new TestTool(Definition(ToolSelectionRules.LINEAR_ALGEBRA_TOOL_ID));
        var readResult = new TestTool(Definition(ToolSelectionRules.READ_RESULT_TOOL_ID, activation: ToolActivation.CONTEXT));
        var showResult = new TestTool(Definition(ToolSelectionRules.SHOW_RESULT_TOOL_ID, activation: ToolActivation.CONTEXT));
        var offer = await this.OfferAsync(new ChatThread(), createTable, calculate, createDocument, describeTemplate, linearAlgebra, readResult, showResult, this.WeatherTool());

        var bySearch = ToolLoad.Prepare(offer, new ChatThread(), [ToolSelectionRules.CREATE_TABLE_TOOL_ID, ToolSelectionRules.CREATE_DOCUMENT_TOOL_ID, ToolSelectionRules.LINEAR_ALGEBRA_TOOL_ID]);

        Assert.That(bySearch.NewTools.Select(tool => tool.Definition.Id), Is.EqualTo(new[]
        {
            ToolSelectionRules.CREATE_TABLE_TOOL_ID,
            ToolSelectionRules.CALCULATE_TOOL_ID,
            ToolSelectionRules.CREATE_DOCUMENT_TOOL_ID,
            ToolSelectionRules.DESCRIBE_DOCUMENT_TEMPLATE_TOOL_ID,
            ToolSelectionRules.LINEAR_ALGEBRA_TOOL_ID,
            ToolSelectionRules.READ_RESULT_TOOL_ID,
            ToolSelectionRules.SHOW_RESULT_TOOL_ID,
        }));
    }

    [Test]
    public async Task TheNextMessageBringsTheLoadedToolsRightAway()
    {
        var run = await this.RunAsync([Search(TRAINS)], [Search(WEATHER)]);

        // Stored and opened again, the way the chat is:
        var stored = JsonSerializer.Deserialize<ChatThread>(JsonSerializer.Serialize(run.Thread, WorkspaceBehaviour.JSON_OPTIONS), WorkspaceBehaviour.JSON_OPTIONS)!;
        var offer = await this.OfferAsync(stored, this.WeatherTool(), this.TrainTool(), new TestTool(Definition()));

        Assert.That(offer.ToolsAtStart.Select(tool => tool.Definition.Id), Is.EqualTo(new[] { SEARCH, TRAINS, WEATHER }));
    }

    [Test]
    public async Task AFoundToolShowsItsChart()
    {
        const string CHART_ARGUMENTS = """{"type": "bar", "title": "Sales 2025", "x_axis": "category", "x": ["Q1", "Q2"], "series": [{"name": "Product A", "data": [12, 15]}]}""";

        var offer = await this.OfferAsync(new ChatThread(), this.WeatherTool(), this.TrainTool(), new RenderChartTool());
        var run = await this.RunAsync(offer, new ChatThread(), WITHOUT_QUESTIONS, null, [Search("bar chart")], [new("call", ToolSelectionRules.RENDER_CHART_TOOL_ID, CHART_ARGUMENTS, true)]);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(offer.ToolsAtStart.Select(tool => tool.Definition.Id), Does.Not.Contain(ToolSelectionRules.RENDER_CHART_TOOL_ID), "The model has to load the tool first.");
            Assert.That(run.Adapter.Loaded, Is.EqualTo(new[] { ToolSelectionRules.RENDER_CHART_TOOL_ID }));
            Assert.That(run.Text, Does.StartWith(ChatChartMarkdown.Anchor("c1")).And.Contain("Sales 2025").And.EndWith(ANSWER));
        }
    }

    [Test]
    public void ACopyOfTheChatLoadsForBoth()
    {
        // A profile change, for example, continues the answer with a copy of the chat:
        var thread = new ChatThread();
        var copy = thread with { Name = "Copy" };

        copy.RememberLoadedTools([WEATHER, TRAINS]);
        copy.RememberLoadedTools([TRAINS]);

        Assert.That(thread.LoadedToolIds, Is.EqualTo(new[] { WEATHER, TRAINS }));
    }

    private TestTool WeatherTool() => new(Describe(WEATHER, "Tells the weather.", WEATHER_RULES), execute: _ =>
    {
        this.runs++;
        return new() { TextContent = RESULT };
    });

    private TestTool TrainTool() => new(Describe(TRAINS, "Finds trains.", TRAIN_RULES)) { OutboundData = ToolOutboundData.NONE };

    private static ToolDefinition Describe(string toolId, string description, string instructions)
    {
        var definition = Definition(toolId);
        return definition with
        {
            SystemPromptInstructions = instructions,
            Function = definition.Function with { DescriptionForLLM = description },
        };
    }

    /// <summary>
    /// Offers the tools to a model whose context window is so small that it has to search them.
    /// </summary>
    private Task<ToolOffer> OfferAsync(ChatThread thread, params IToolImplementation[] tools)
    {
        var registry = this.CreateRegistry([new CodeToolSource([..tools, new SearchToolsTool()], [new TestCollection(TRAVEL, ConfidenceLevel.NONE, WEATHER, TRAINS) { SystemPromptInstructions = TRAVEL_RULES }])]);
        var provider = ToolCapableProvider() with { CapabilityOverrides = new() { FunctionCalling = true, ContextWindowTokens = 100 } };
        return registry.GetOfferAsync(this.ContextFor(provider) with { ChatThread = thread }, tools.Select(tool => registry.GetCollectionId(tool.GetDefinition().Id)).Distinct(), mayRunTools: true);
    }

    private Task<Run> RunAsync(params ToolCallingRequestedCall[][] rounds) => this.RunAsync(new ChatThread(), WITHOUT_QUESTIONS, null, rounds);

    private async Task<Run> RunAsync(ChatThread thread, ToolApprovalPolicy approval, Action<ContentText>? onStreaming, params ToolCallingRequestedCall[][] rounds)
    {
        //
        // The offer is made before the chat keeps any tool back, as in an answer which reads a mail first:
        //
        var offer = await this.OfferAsync(new ChatThread(), this.WeatherTool(), this.TrainTool());
        return await this.RunAsync(offer, thread, approval, onStreaming, rounds);
    }

    private async Task<Run> RunAsync(ToolOffer offer, ChatThread thread, ToolApprovalPolicy approval, Action<ContentText>? onStreaming, params ToolCallingRequestedCall[][] rounds)
    {
        var answer = new ContentText();
        answer.StreamingEvent = () =>
        {
            onStreaming?.Invoke(answer);
            return Task.CompletedTask;
        };

        var adapter = new CallingAdapter(rounds);
        var context = new ToolCallingLoopContext
        {
            ChatThread = thread,
            Offer = offer,
            ToolExecutor = this.CreateToolExecutor(),
            Provider = new NoProvider(),
            CurrentAssistantContent = answer,
            ProviderInstanceName = "Test provider",
            ProviderType = LLMProviders.NONE,
            ModelId = "test-model",
            ToolApproval = approval,
        };

        var shown = new ContentText();
        await foreach (var chunk in new ToolCallingLoop(NullLogger<ToolCallingLoop>.Instance).RunAsync(adapter, context))
            shown.ApplyStreamChunk(chunk, "test-model", 1);

        return new(adapter, answer, thread, shown.Text);
    }

    private static ToolCallingRequestedCall Search(string query) => new("call", SEARCH, JsonSerializer.Serialize(new { query }), true);

    private static ToolCallingRequestedCall Call(string toolName) => new("call", toolName, "{}", true);

    private sealed record Run(CallingAdapter Adapter, ContentText Answer, ChatThread Thread, string Text);

    /// <summary>
    /// A model which makes the given calls, one list per round, and then answers.
    /// </summary>
    private sealed class CallingAdapter(ToolCallingRequestedCall[][] rounds) : IToolCallingProviderAdapter
    {
        /// <summary>
        /// The results the loop handed back, in the order it did.
        /// </summary>
        public List<string> Results { get; } = [];

        /// <summary>
        /// The tools the loop loaded, in the order it did.
        /// </summary>
        public List<string> Loaded { get; } = [];

        /// <summary>
        /// How many rounds the loop asked for.
        /// </summary>
        public int RequestedRounds { get; private set; }

        /// <inheritdoc />
        public IReadOnlyList<string> RecordedRequestTexts => [];

        /// <inheritdoc />
        public async IAsyncEnumerable<ToolCallingStreamEvent> ExecuteRoundAsync(string? finalResponseInstruction, bool mayCallTools, [EnumeratorCancellation] CancellationToken token = default)
        {
            await Task.Yield();
            var calls = mayCallTools ? rounds.ElementAtOrDefault(this.RequestedRounds) ?? [] : [];
            this.RequestedRounds++;
            if (calls.Length is 0)
                yield return ToolCallingStreamEvent.TextDelta(ANSWER);

            yield return ToolCallingStreamEvent.RoundCompleted(new ToolCallingRound(calls.Length is 0 ? ANSWER : string.Empty, calls, []));
        }

        /// <inheritdoc />
        public void RecordAssistantTurn()
        {
        }

        /// <inheritdoc />
        public void RecordToolResult(string callId, string content, bool isError = false) => this.Results.Add(content);

        /// <inheritdoc />
        public void RecordLoadedTools(string callId, string content, IReadOnlyList<RunnableTool> loadedTools)
        {
            this.Results.Add(content);
            this.Loaded.AddRange(loadedTools.Select(tool => tool.Definition.Id));
        }
    }
}