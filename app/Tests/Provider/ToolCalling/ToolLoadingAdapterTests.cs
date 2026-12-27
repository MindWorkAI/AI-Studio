using System.Text.Json;

using AIStudio.Models;
using AIStudio.Provider;
using AIStudio.Provider.Anthropic;
using AIStudio.Provider.OpenAI;
using AIStudio.Tools.ToolCallingSystem;
using AIStudio.Tools.ToolCallingSystem.Harness;

using Microsoft.Extensions.Logging.Abstractions;

namespace AIStudio.Tests.Provider.ToolCalling;

/// <summary>
/// Checks how each provider API brings the model a tool in the middle of an answer.
/// </summary>
/// <remarks>
/// Every conversation here calls the search twice, loads one tool each time, and then answers. What the calls look like
/// is made up; what counts is what the requests hold.
/// </remarks>
[TestFixture]
public sealed class ToolLoadingAdapterTests
{
    private const string SEARCH_TOOL = "search_test_tools";
    private const string FIRST_TOOL = "first_tool";
    private const string SECOND_TOOL = "second_tool";
    private const string FIRST_RESULT = "The first tool is available from now on.";
    private const string SECOND_RESULT = "The second tool is available from now on.";
    private const string FINAL_INSTRUCTION = "No more tools are available. Provide the best possible final answer.";

    [Test]
    public async Task AClaudeWhichKnowsDeferredToolsHasEveryToolInItsListFromTheStart()
    {
        var requests = await ClaudeConversation(ToolLoading.DEFERRED_TOOLS);

        var tools = Tools(requests[0]);
        using (Assert.EnterMultipleScope())
        {
            Assert.That(tools.Select(Name), Is.EqualTo(new[] { SEARCH_TOOL, FIRST_TOOL, SECOND_TOOL }));
            Assert.That(tools[0].TryGetProperty("defer_loading", out _), Is.False, "The model has to see the search, and a list of nothing but deferred tools is refused.");
            Assert.That(tools.Skip(1).Select(tool => tool.GetProperty("defer_loading").GetBoolean()), Is.All.True);
            Assert.That(requests.Select(request => request.GetProperty("tools").GetRawText()).Distinct().ToList(), Has.Count.EqualTo(1), "The model refuses a request once the list changed after it thought about it.");
        }
    }

    [Test]
    public async Task AClaudeWhichKnowsDeferredToolsReadsAReferenceToALoadedTool()
    {
        var requests = await ClaudeConversation(ToolLoading.DEFERRED_TOOLS);

        var results = requests[1].GetProperty("messages").EnumerateArray().Last();
        Assert.That(results.GetProperty("content").GetRawText(), Is.EqualTo($$"""[{"type":"tool_result","tool_use_id":"call_1","content":[{"type":"tool_reference","tool_name":"{{FIRST_TOOL}}"}]},{"type":"text","text":"{{FIRST_RESULT}}"}]"""));
    }

    [Test]
    public async Task TheTextAboutLoadedToolsStandsBehindEveryResultOfTheRound()
    {
        var requests = new List<JsonElement>();
        var offer = Offer();
        var adapter = ClaudeAdapter(requests, ToolLoading.DEFERRED_TOOLS, offer);
        await RunRound(adapter);
        adapter.RecordAssistantTurn();
        adapter.RecordLoadedTools("call_1", FIRST_RESULT, offer.Load([FIRST_TOOL]));
        adapter.RecordToolResult("call_2", "Sunny, 24 degrees.");
        await RunRound(adapter);

        var content = requests[1].GetProperty("messages").EnumerateArray().Last().GetProperty("content").EnumerateArray().ToList();
        using (Assert.EnterMultipleScope())
        {
            Assert.That(content.Select(block => block.GetProperty("type").GetString()), Is.EqualTo(new[] { "tool_result", "tool_result", "text" }), "A text between two results is refused.");
            Assert.That(content[1].GetProperty("content").GetString(), Is.EqualTo("Sunny, 24 degrees."));
            Assert.That(adapter.RecordedRequestTexts, Does.Contain(FIRST_RESULT), "The text takes its place in the context window.");
        }
    }

    [Test]
    public async Task AnOlderClaudeGetsALoadedToolAtTheEndOfItsList()
    {
        var requests = await ClaudeConversation(ToolLoading.TOOL_LIST);

        using (Assert.EnterMultipleScope())
        {
            AssertToolsAreAppended(requests);
            Assert.That(requests.Select(request => request.GetRawText()), Has.None.Contains("defer_loading").And.None.Contains("tool_reference"), "The model knows neither of them.");
            Assert.That(requests[1].GetProperty("messages").EnumerateArray().Last().GetProperty("content")[0].GetProperty("content").GetString(), Is.EqualTo(FIRST_RESULT));
        }
    }

    [Test]
    public async Task AGptWhichKnowsTheItemGetsALoadedToolWithinTheConversation()
    {
        var requests = await ResponsesConversation(ToolLoading.INPUT_ITEM);

        var input = requests[2].GetProperty("input").EnumerateArray().ToList();
        var items = input.Where(IsAdditionalToolsItem).ToList();
        using (Assert.EnterMultipleScope())
        {
            Assert.That(requests.Select(request => request.GetProperty("tools").GetRawText()).Distinct().ToList(), Has.Count.EqualTo(1), "The model forgets what it thought once the list changed.");
            Assert.That(Tools(requests[2]).Select(Name), Is.EqualTo(new[] { SEARCH_TOOL }));
            Assert.That(items.Select(item => item.GetProperty("role").GetString()), Is.EqualTo(new[] { "developer", "developer" }));
            Assert.That(items.Select(item => Name(item.GetProperty("tools")[0])), Is.EqualTo(new[] { FIRST_TOOL, SECOND_TOOL }));
            Assert.That(input.FindIndex(IsAdditionalToolsItem), Is.EqualTo(input.FindIndex(IsResult) + 1), "The tool stands behind the results of its round and keeps its place.");
        }
    }

    [Test]
    public async Task ToolsOfOneRoundComeInOneItemBehindAllResults()
    {
        var requests = new List<JsonElement>();
        var offer = Offer();
        var adapter = ResponsesAdapter(requests, ToolLoading.INPUT_ITEM, offer);
        await RunRound(adapter);
        adapter.RecordAssistantTurn();
        adapter.RecordLoadedTools("call_1", FIRST_RESULT, offer.Load([FIRST_TOOL]));
        adapter.RecordLoadedTools("call_2", SECOND_RESULT, offer.Load([SECOND_TOOL]));
        await RunRound(adapter);

        var input = requests[1].GetProperty("input").EnumerateArray().TakeLast(3).ToList();
        using (Assert.EnterMultipleScope())
        {
            Assert.That(input.Take(2).All(IsResult), Is.True);
            Assert.That(input[2].GetProperty("tools").EnumerateArray().Select(Name), Is.EqualTo(new[] { FIRST_TOOL, SECOND_TOOL }));
        }
    }

    [Test]
    public async Task AnyOtherGptGetsALoadedToolAtTheEndOfItsList()
    {
        var requests = await ResponsesConversation(ToolLoading.UNKNOWN);

        using (Assert.EnterMultipleScope())
        {
            AssertToolsAreAppended(requests);
            Assert.That(requests.Select(request => request.GetRawText()), Has.None.Contains("additional_tools"));
        }
    }

    [Test]
    public async Task TheChatCompletionApiGetsALoadedToolAtTheEndOfItsList()
    {
        var requests = new List<JsonElement>();
        var offer = Offer();
        await RunConversation(ChatCompletionAdapter(requests, offer), offer);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(requests.Take(3).Select(request => Tools(request).Select(tool => Name(tool.GetProperty("function"))).ToList()), Is.EqualTo(ToolsPerRound()));
            Assert.That(requests[1].GetProperty("messages").EnumerateArray().Last().GetProperty("content").GetString(), Is.EqualTo(FIRST_RESULT));
        }
    }

    [TestCase(ToolLoading.DEFERRED_TOOLS)]
    [TestCase(ToolLoading.INPUT_ITEM)]
    public async Task EveryRequestIsTheBeginningOfTheNextOne(ToolLoading loading)
    {
        //
        // The model checks what it thought in the earlier rounds against the requests it got back then, tools included:
        //
        var requests = loading is ToolLoading.DEFERRED_TOOLS ? await ClaudeConversation(loading) : await ResponsesConversation(loading);
        var conversation = loading is ToolLoading.DEFERRED_TOOLS ? "messages" : "input";

        using (Assert.EnterMultipleScope())
            foreach (var (before, after) in requests.Zip(requests.Skip(1)))
            {
                var partsBefore = before.GetProperty(conversation).EnumerateArray().Select(part => part.GetRawText()).ToList();
                var partsAfter = after.GetProperty(conversation).EnumerateArray().Select(part => part.GetRawText()).ToList();
                Assert.That(partsAfter.Take(partsBefore.Count), Is.EqualTo(partsBefore));
                Assert.That(partsAfter, Has.Count.GreaterThan(partsBefore.Count));
                Assert.That(after.GetProperty("tools").GetRawText(), Is.EqualTo(before.GetProperty("tools").GetRawText()));
            }
    }

    [TestCase(ToolLoading.DEFERRED_TOOLS)]
    [TestCase(ToolLoading.TOOL_LIST)]
    public async Task ASecondAttemptAfterLoadingAToolSendsTheSameRequestToClaude(ToolLoading loading)
    {
        var requests = new List<JsonElement>();
        var offer = Offer();
        await AssertSecondAttemptIsTheSame(ClaudeAdapter(requests, loading, offer), requests, offer);
    }

    [TestCase(ToolLoading.INPUT_ITEM)]
    [TestCase(ToolLoading.UNKNOWN)]
    public async Task ASecondAttemptAfterLoadingAToolSendsTheSameRequestToGpt(ToolLoading loading)
    {
        var requests = new List<JsonElement>();
        var offer = Offer();
        await AssertSecondAttemptIsTheSame(ResponsesAdapter(requests, loading, offer), requests, offer);
    }

    [Test]
    public async Task TheLimitsOfStrictToolsCountTheDeferredToolsAsWell()
    {
        var requests = new List<JsonElement>();
        var adapter = ClaudeAdapter(requests, ToolLoading.DEFERRED_TOOLS, Offer(), new StrictToolLimits(2, null, null));

        await RunRound(adapter);

        Assert.That(Tools(requests[0]).Select(tool => tool.GetProperty("strict").GetBoolean()), Is.EqualTo(new[] { true, true, false }), "Whether Anthropic counts a deferred tool is not documented, so the request stays within the limits either way.");
    }

    private static async Task AssertSecondAttemptIsTheSame(IToolCallingProviderAdapter adapter, List<JsonElement> requests, ToolOffer offer)
    {
        await RunRound(adapter);
        adapter.RecordAssistantTurn();
        adapter.RecordLoadedTools("call_1", FIRST_RESULT, offer.Load([FIRST_TOOL]));
        await RunRound(adapter);
        await RunRound(adapter);

        Assert.That(requests[2].GetRawText(), Is.EqualTo(requests[1].GetRawText()));
    }

    private static void AssertToolsAreAppended(List<JsonElement> requests) => Assert.That(requests.Take(3).Select(request => Tools(request).Select(Name).ToList()), Is.EqualTo(ToolsPerRound()));

    private static List<List<string>> ToolsPerRound() => [[SEARCH_TOOL], [SEARCH_TOOL, FIRST_TOOL], [SEARCH_TOOL, FIRST_TOOL, SECOND_TOOL]];

    private static async Task<List<JsonElement>> ClaudeConversation(ToolLoading loading)
    {
        var requests = new List<JsonElement>();
        var offer = Offer();
        await RunConversation(ClaudeAdapter(requests, loading, offer), offer);
        return requests;
    }

    private static async Task<List<JsonElement>> ResponsesConversation(ToolLoading loading)
    {
        var requests = new List<JsonElement>();
        var offer = Offer();
        await RunConversation(ResponsesAdapter(requests, loading, offer), offer);
        return requests;
    }

    /// <summary>
    /// Runs two rounds which load a tool each, and the final round behind them.
    /// </summary>
    private static async Task RunConversation(IToolCallingProviderAdapter adapter, ToolOffer offer)
    {
        await RunRound(adapter);
        adapter.RecordAssistantTurn();
        adapter.RecordLoadedTools("call_1", FIRST_RESULT, offer.Load([FIRST_TOOL]));
        await RunRound(adapter);
        adapter.RecordAssistantTurn();
        adapter.RecordLoadedTools("call_2", SECOND_RESULT, offer.Load([SECOND_TOOL]));
        await RunRound(adapter);
        adapter.RecordAssistantTurn();
        adapter.RecordToolResult("call_3", "Sunny, 24 degrees.");
        await RunRound(adapter, FINAL_INSTRUCTION);
    }

    private static async Task RunRound(IToolCallingProviderAdapter adapter, string? finalResponseInstruction = null)
    {
        await foreach (var _ in adapter.ExecuteRoundAsync(finalResponseInstruction, finalResponseInstruction is null))
        {
        }
    }

    private static AnthropicToolCallingAdapter ClaudeAdapter(List<JsonElement> requests, ToolLoading loading, ToolOffer offer, StrictToolLimits limits = default)
    {
        var profile = new ModelProfile { ToolLoading = loading, StrictTools = limits };
        return new(new Model("claude-test", null), profile, [new TextMessage("How is the weather?", "user")], "You are a helpful assistant.", 1024, new Dictionary<string, object>(), offer, (request, streamEnd, token) => Answer(requests, request,
        [
            """{"type":"message_start","message":{"id":"msg_1","type":"message","role":"assistant","content":[],"usage":{"input_tokens":1200,"output_tokens":1}}}""",
            """{"type":"content_block_start","index":0,"content_block":{"type":"tool_use","id":"call_1","name":"search_test_tools","input":{}}}""",
            """{"type":"content_block_stop","index":0}""",
            """{"type":"message_delta","delta":{"stop_reason":"tool_use","stop_sequence":null},"usage":{"output_tokens":20}}""",
            """{"type":"message_stop"}""",
        ], streamEnd, token), new AnthropicStrictToolRefusals(), NullLogger.Instance);
    }

    private static ResponsesToolCallingAdapter ResponsesAdapter(List<JsonElement> requests, ToolLoading loading, ToolOffer offer) => new(new Model("gpt-test", null), new ModelProfile { ToolLoading = loading }, [new TextMessage("How is the weather?", "user")], new Dictionary<string, object>(), offer, (request, streamEnd, token) => Answer(requests, request,
    [
        """{"type":"response.completed","response":{"id":"resp_1","model":"gpt-test","output":[{"type":"function_call","call_id":"call_1","name":"search_test_tools","arguments":"{}"}]}}""",
    ], streamEnd, token));

    private static ChatCompletionToolCallingAdapter<ChatCompletionAPIRequest> ChatCompletionAdapter(List<JsonElement> requests, ToolOffer offer) => new((_, _, tools) => Task.FromResult(new ChatCompletionAPIRequest("model-a", [], true) { Tools = tools }), new TextMessage("You are a helpful assistant.", "system"), new Dictionary<string, object>(), offer, false, true, (request, streamEnd, token) => Answer(requests, request,
    [
        """{"choices":[{"index":0,"delta":{"tool_calls":[{"index":0,"id":"call_1","type":"function","function":{"name":"search_test_tools","arguments":"{}"}}]}}]}""",
        "[DONE]",
    ], streamEnd, token), _ => [], NullLogger.Instance);

    /// <summary>
    /// Keeps a request as it is sent, and answers it.
    /// </summary>
    private static IAsyncEnumerable<ServerSentEvent> Answer<TRequest>(List<JsonElement> requests, TRequest request, string[] round, ServerSentEventStreamEnd streamEnd, CancellationToken token)
    {
        using var json = JsonDocument.Parse(JsonSerializer.Serialize(request, ProviderJsonOptions.OPTIONS));
        requests.Add(json.RootElement.Clone());
        return ScriptedStream.Lines(round, streamEnd, token);
    }

    private static List<JsonElement> Tools(JsonElement request) => request.GetProperty("tools").EnumerateArray().ToList();

    private static string Name(JsonElement tool) => tool.GetProperty("name").GetString()!;

    private static bool IsResult(JsonElement item) => item.TryGetProperty("type", out var type) && type.GetString() is "function_call_output";

    private static bool IsAdditionalToolsItem(JsonElement item) => item.TryGetProperty("type", out var type) && type.GetString() is "additional_tools";

    private static ToolOffer Offer() => ToolOffer.WithSearch(Tool(SEARCH_TOOL), [], [Tool(FIRST_TOOL), Tool(SECOND_TOOL)], []);

    /// <summary>
    /// A tool the adapters only read the definition of, and never run.
    /// </summary>
    private static RunnableTool Tool(string name) => new(new ToolDefinition
    {
        Id = name,
        Function = new()
        {
            Name = name,
            DescriptionForLLM = "A made-up tool.",
            Strict = true,
            Parameters = ToolParameterSchemaBuilder.Create().RequiredString("query", "A made-up argument.").Build(),
        },
    }, null!);
}