using System.Text.Json;

using AIStudio.Chat;
using AIStudio.Models;
using AIStudio.Provider;
using AIStudio.Provider.Anthropic;
using AIStudio.Provider.OpenAI;
using AIStudio.Tests.Serialization;
using AIStudio.Tools.ToolCallingSystem;
using AIStudio.Tools.ToolCallingSystem.Harness;

using Microsoft.Extensions.Logging.Abstractions;

namespace AIStudio.Tests.Provider.ToolCalling;

/// <summary>
/// Checks what a round of a tool calling conversation with Anthropic passes on about its cost, that nothing of an
/// answer is used which Anthropic itself calls unusable, and that the final round leaves the conversation unchanged.
/// </summary>
/// <remarks>
/// Every round is a request of its own, and every one of them states at its start what it carried.
/// The adapter passes each of those on and none of the cumulative ones at the end of a message.
/// Which round describes the conversation is the tool calling loop's decision, checked in
/// ToolCallingLoopTests, and so is how often a round is requested whose answer was unusable.
/// </remarks>
[TestFixture]
public sealed class AnthropicToolCallingAdapterTests
{
    private const string MESSAGE_START = """{"type":"message_start","message":{"id":"msg_1","type":"message","role":"assistant","content":[],"usage":{"input_tokens":1200,"output_tokens":1}}}""";
    private const string MESSAGE_STOP = """{"type":"message_stop"}""";
    private const string FINAL_INSTRUCTION = "No more tools are available. Provide the best possible final answer.";
    private const string SCHEMA_ENFORCEMENT_FAILED = """{"type":"message_delta","delta":{"stop_reason":"schema_enforcement_failed","stop_sequence":null,"stop_details":null},"usage":{"output_tokens":20}}""";

    /// <summary>
    /// A block of text, as the model writes it before it calls a tool.
    /// </summary>
    private static readonly string[] TEXT_BLOCK =
    [
        """{"type":"content_block_start","index":0,"content_block":{"type":"text","text":""}}""",
        """{"type":"content_block_delta","index":0,"delta":{"type":"text_delta","text":"Let me look that up."}}""",
        """{"type":"content_block_stop","index":0}""",
    ];

    /// <summary>
    /// A tool call which looks complete: its block was closed, and its arguments are valid JSON.
    /// </summary>
    private static readonly string[] CLOSED_TOOL_USE =
    [
        """{"type":"content_block_start","index":1,"content_block":{"type":"tool_use","id":"toolu_unusable_1","name":"web_search","input":{}}}""",
        """{"type":"content_block_delta","index":1,"delta":{"type":"input_json_delta","partial_json":"{\"query\":\"weather\"}"}}""",
        """{"type":"content_block_stop","index":1}""",
    ];

    /// <summary>
    /// A tool call which broke off where it left the schema: its block was never closed.
    /// </summary>
    private static readonly string[] OPEN_TOOL_USE =
    [
        """{"type":"content_block_start","index":2,"content_block":{"type":"tool_use","id":"toolu_unusable_2","name":"web_search","input":{}}}""",
        """{"type":"content_block_delta","index":2,"delta":{"type":"input_json_delta","partial_json":"{\"query\":\"wea"}}""",
    ];

    /// <summary>
    /// A round which calls a tool, and whose answer is fine.
    /// </summary>
    private static readonly string[] TOOL_ROUND =
    [
        MESSAGE_START,
        """{"type":"content_block_start","index":0,"content_block":{"type":"thinking","thinking":"","signature":""}}""",
        """{"type":"content_block_delta","index":0,"delta":{"type":"signature_delta","signature":"c3ludGhldGlj"}}""",
        """{"type":"content_block_stop","index":0}""",
        """{"type":"content_block_start","index":1,"content_block":{"type":"tool_use","id":"toolu_1","name":"web_search","input":{}}}""",
        """{"type":"content_block_delta","index":1,"delta":{"type":"input_json_delta","partial_json":"{\"query\":\"weather\"}"}}""",
        """{"type":"content_block_stop","index":1}""",
        """{"type":"message_delta","delta":{"stop_reason":"tool_use","stop_sequence":null},"usage":{"output_tokens":20}}""",
        MESSAGE_STOP,
    ];

    /// <summary>
    /// A round which answers.
    /// </summary>
    private static readonly string[] ANSWER_ROUND =
    [
        MESSAGE_START,
        """{"type":"content_block_start","index":0,"content_block":{"type":"text","text":""}}""",
        """{"type":"content_block_delta","index":0,"delta":{"type":"text_delta","text":"It is sunny."}}""",
        """{"type":"content_block_stop","index":0}""",
        """{"type":"message_delta","delta":{"stop_reason":"end_turn","stop_sequence":null},"usage":{"output_tokens":30}}""",
        MESSAGE_STOP,
    ];

    /// <summary>
    /// What an answer which failed its schema may hold.
    /// </summary>
    private static IEnumerable<TestCaseData> UnusableAnswers()
    {
        yield return new TestCaseData((object)Unusable()).SetArgDisplayNames("nothing at all");
        yield return new TestCaseData((object)Unusable(TEXT_BLOCK)).SetArgDisplayNames("text alone, with the call missing");
        yield return new TestCaseData((object)Unusable(CLOSED_TOOL_USE)).SetArgDisplayNames("a call which looks complete");
        yield return new TestCaseData((object)Unusable(OPEN_TOOL_USE)).SetArgDisplayNames("a call which was cut off");
        yield return new TestCaseData((object)Unusable(TEXT_BLOCK, CLOSED_TOOL_USE, OPEN_TOOL_USE)).SetArgDisplayNames("text, a complete call, and a cut off one");
    }

    [Test]
    public async Task EveryRoundPassesOnWhatItsRequestCarried()
    {
        var adapter = Adapter(
        [
            """{"type":"message_start","message":{"id":"msg_1","type":"message","role":"assistant","content":[],"usage":{"input_tokens":1200,"output_tokens":1}}}""",
            """{"type":"content_block_start","index":0,"content_block":{"type":"tool_use","id":"toolu_1","name":"web_search","input":{}}}""",
            """{"type":"content_block_delta","index":0,"delta":{"type":"input_json_delta","partial_json":"{\"query\":\"weather\"}"}}""",
            """{"type":"content_block_stop","index":0}""",
            """{"type":"message_delta","delta":{"stop_reason":"tool_use","stop_sequence":null},"usage":{"output_tokens":20}}""",
            """{"type":"message_stop"}""",
        ],
        [
            """{"type":"message_start","message":{"id":"msg_2","type":"message","role":"assistant","content":[],"usage":{"input_tokens":9800,"output_tokens":1}}}""",
            """{"type":"content_block_start","index":0,"content_block":{"type":"text","text":""}}""",
            """{"type":"content_block_delta","index":0,"delta":{"type":"text_delta","text":"It is sunny."}}""",
            """{"type":"content_block_stop","index":0}""",
            """{"type":"message_delta","delta":{"stop_reason":"end_turn","stop_sequence":null},"usage":{"input_tokens":12000,"output_tokens":30}}""",
            """{"type":"message_stop"}""",
        ]);

        var firstRound = await Usages(adapter);

        //
        // What the loop does between two rounds: the model's turn and the tool's result become part
        // of the next request.
        //
        adapter.RecordAssistantTurn();
        adapter.RecordToolResult("toolu_1", "Sunny, 24 degrees.");

        var secondRound = await Usages(adapter);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(firstRound, Is.EqualTo(new[] { 1200 }), "The first round states the conversation up to the question.");
            Assert.That(secondRound, Is.EqualTo(new[] { 9800 }), "The second round states its own request, and the cumulative number at its end stays behind.");
        }
    }

    [Test]
    public async Task TheTextStillGoesOutNextToTheUsage()
    {
        var adapter = Adapter(
        [
            """{"type":"message_start","message":{"id":"msg_1","type":"message","role":"assistant","content":[],"usage":{"input_tokens":1200,"output_tokens":1}}}""",
            """{"type":"content_block_start","index":0,"content_block":{"type":"text","text":""}}""",
            """{"type":"content_block_delta","index":0,"delta":{"type":"text_delta","text":"Hello."}}""",
            """{"type":"content_block_stop","index":0}""",
            """{"type":"message_stop"}""",
        ]);

        var written = new List<string>();
        await foreach (var streamEvent in adapter.ExecuteRoundAsync(null, true))
            if (streamEvent.Delta is { Content.Length: > 0 } delta)
                written.Add(delta.Content);

        Assert.That(written, Is.EqualTo(new[] { "Hello." }));
    }

    [Test]
    public async Task ARoundWhoseStreamWasCutOffEndsWithoutAnOutcome()
    {
        //
        // A message which ended although its stream did not: the user stopped the answer, or the connection broke,
        // right after the closing event. Every adapter treats a stream which was cut off alike, so the loop never
        // runs a call the user no longer wants:
        //
        string[] toolUse =
        [
            """{"type":"message_start","message":{"id":"msg_1","type":"message","role":"assistant","content":[],"usage":{"input_tokens":1200,"output_tokens":1}}}""",
            """{"type":"content_block_start","index":0,"content_block":{"type":"tool_use","id":"toolu_1","name":"web_search","input":{}}}""",
            """{"type":"content_block_delta","index":0,"delta":{"type":"input_json_delta","partial_json":"{\"query\":\"weather\"}"}}""",
            """{"type":"content_block_stop","index":0}""",
            """{"type":"message_delta","delta":{"stop_reason":"tool_use","stop_sequence":null},"usage":{"output_tokens":20}}""",
            """{"type":"message_stop"}""",
        ];

        using (Assert.EnterMultipleScope())
        {
            Assert.That(await ScriptedStream.RoundCompletesAsync(Adapter([..toolUse, ScriptedStream.CUT_OFF])), Is.False, "A stream which was cut off is a failed round, even after the message ended.");
            Assert.That(await ScriptedStream.RoundCompletesAsync(Adapter(toolUse)), Is.True, "The same stream, closed by the provider, completes the round.");
        }
    }

    [TestCaseSource(nameof(UnusableAnswers))]
    public async Task AnAnswerWhichFailedItsSchemaIsDiscarded(string[] round)
    {
        var events = await Events(Adapter(round));

        using (Assert.EnterMultipleScope())
        {
            Assert.That(events.Where(streamEvent => streamEvent.Kind is ToolCallingStreamEventKind.ROUND_COMPLETED), Is.Empty, "Without an outcome, the loop has no call to run.");
            Assert.That(events.Where(streamEvent => streamEvent.Kind is ToolCallingStreamEventKind.ROUND_DISCARDED).Select(streamEvent => streamEvent.DiscardReason), Is.EqualTo(new[] { "schema_enforcement_failed" }), "The loop learns once that the answer is unusable, and why.");
            Assert.That(events[^1].Kind, Is.EqualTo(ToolCallingStreamEventKind.ROUND_DISCARDED), "Nothing follows after that.");
        }
    }

    [Test]
    public async Task NothingOfADiscardedAnswerGoesBack()
    {
        //
        // The second attempt has to be the very same request: Anthropic checks the thinking of the rounds before against
        // the conversation it belongs to. And an answer which failed its schema must not be part of any conversation.
        //
        var requests = new List<string>();
        var adapter = RecordingAdapter(requests, TOOL_ROUND, Unusable(TEXT_BLOCK, CLOSED_TOOL_USE, OPEN_TOOL_USE), ANSWER_ROUND);

        await Events(adapter);
        adapter.RecordAssistantTurn();
        adapter.RecordToolResult("toolu_1", "Sunny, 24 degrees.");
        var recordedBefore = adapter.RecordedRequestTexts.ToList();

        await Events(adapter);

        // The loop records no turn for a discarded round. If it ever did, there must be nothing to record:
        adapter.RecordAssistantTurn();
        var recordedAfter = adapter.RecordedRequestTexts.ToList();

        await Events(adapter);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(requests, Has.Count.EqualTo(3));
            Assert.That(requests[1], Does.Contain("toolu_1").And.Contains("Sunny, 24 degrees."), "The round before is part of the request.");
            Assert.That(requests[2], Is.EqualTo(requests[1]), "The second attempt sends the same request, not one byte more or less.");
            Assert.That(recordedAfter, Is.EqualTo(recordedBefore), "What is not sent back is not counted either.");
        }
    }

    [Test]
    public async Task ADiscardedAnswerWhoseStreamWasCutOffIsAFailedRound()
    {
        //
        // The user stopped the answer, or the connection broke, right after the reason arrived. Nobody waits for a
        // second attempt then, or the user was told about the error already.
        //
        var events = await Events(Adapter([MESSAGE_START, ..CLOSED_TOOL_USE, SCHEMA_ENFORCEMENT_FAILED, ScriptedStream.CUT_OFF]));

        Assert.That(events.Select(streamEvent => streamEvent.Kind), Is.All.EqualTo(ToolCallingStreamEventKind.TEXT_DELTA), "Neither an outcome nor a reason to ask again.");
    }

    [Test]
    public async Task TheLoopAsksAgainInsteadOfRunningTheCallsOfADiscardedAnswer()
    {
        //
        // The loop and the adapter together. A call which ran, or was refused, would leave the model's turn and its
        // result in the second request.
        //
        var requests = new List<string>();
        var adapter = RecordingAdapter(requests, Unusable(TEXT_BLOCK, CLOSED_TOOL_USE, OPEN_TOOL_USE), ANSWER_ROUND);
        var answer = new ContentText { InitialRemoteWait = true };
        var loop = new ToolCallingLoop(NullLogger<ToolCallingLoop>.Instance);
        await foreach (var chunk in loop.RunAsync(adapter, LoopContext()))
            answer.ApplyStreamChunk(chunk, "claude-test", 1);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(requests, Has.Count.EqualTo(2));
            Assert.That(requests[1], Is.EqualTo(requests[0]));
            Assert.That(answer.Text, Is.EqualTo("It is sunny."), "The user reads the second answer alone.");
        }
    }

    [Test]
    public async Task TheFinalRoundOnlyAddsToTheRequestBefore()
    {
        //
        // The thinking of the round before goes back as well, and newer models refuse it once the system prompt, the
        // tools, or an earlier message changed. So the request before has to be found in the final one, part by part.
        //
        var requests = new List<string>();
        var adapter = RecordingAdapter(requests, OfferedTools(), [], TOOL_ROUND, TOOL_ROUND, ANSWER_ROUND);
        await RunToolRound(adapter);
        await RunToolRound(adapter);
        await Events(adapter, FINAL_INSTRUCTION);

        using var requestBefore = JsonDocument.Parse(requests[1]);
        using var finalRequest = JsonDocument.Parse(requests[2]);
        var before = requestBefore.RootElement;
        var final = finalRequest.RootElement;
        var messagesBefore = before.GetProperty("messages").EnumerateArray().Select(message => message.GetRawText()).ToList();
        var finalMessages = final.GetProperty("messages").EnumerateArray().ToList();

        using (Assert.EnterMultipleScope())
        {
            Assert.That(final.GetProperty("system").GetRawText(), Is.EqualTo(before.GetProperty("system").GetRawText()));
            Assert.That(final.GetProperty("tools").GetRawText(), Is.EqualTo(before.GetProperty("tools").GetRawText()));
            Assert.That(final.GetProperty("tools").GetArrayLength(), Is.EqualTo(1));
            Assert.That(finalMessages.Take(messagesBefore.Count).Select(message => message.GetRawText()), Is.EqualTo(messagesBefore));
            Assert.That(before.TryGetProperty("tool_choice", out _), Is.False, "As long as the model may call tools, the choice is its own.");
            Assert.That(final.GetProperty("tool_choice").GetRawText(), Is.EqualTo("""{"type":"none"}"""));
        }

        //
        // What is new: the turn of the model with its thinking, the results, and behind them the instruction. Anthropic
        // refuses text which stands before the results.
        //
        var added = finalMessages.Skip(messagesBefore.Count).ToList();
        Assert.That(added.Select(message => message.GetProperty("role").GetString()), Is.EqualTo(new[] { "assistant", "user", "user" }));
        using (Assert.EnterMultipleScope())
        {
            Assert.That(added[0].GetRawText(), Does.Contain("c3ludGhldGlj"), "Without the thinking, this test would check nothing.");
            Assert.That(added[1].GetProperty("content").EnumerateArray().Select(block => block.GetProperty("type").GetString()), Is.All.EqualTo("tool_result"));
            Assert.That(added[2].GetProperty("content").GetString(), Is.EqualTo(FINAL_INSTRUCTION));
        }
    }

    [Test]
    public async Task TheToolChoiceOfTheProviderSettingsHoldsUntilTheFinalRound()
    {
        //
        // Somebody set a tool choice in the additional API parameters, e.g., to get one call at a time. Next to ours, the
        // final request would name it twice.
        //
        var requests = new List<string>();
        var apiParameters = new Dictionary<string, object>
        {
            ["tool_choice"] = new Dictionary<string, object> { ["type"] = "auto", ["disable_parallel_tool_use"] = true },
            ["top_k"] = 40,
        };

        var adapter = RecordingAdapter(requests, OfferedTools(), apiParameters, TOOL_ROUND, ANSWER_ROUND);
        await RunToolRound(adapter);
        await Events(adapter, FINAL_INSTRUCTION);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(ToolChoices(requests[0]), Is.EqualTo(new[] { """{"type":"auto","disable_parallel_tool_use":true}""" }));
            Assert.That(ToolChoices(requests[1]), Is.EqualTo(new[] { """{"type":"none"}""" }));
            Assert.That(requests[1], Does.Contain("\"top_k\":40"), "The other parameters stay.");
            Assert.That(apiParameters, Has.Count.EqualTo(2), "The parameters of the caller stay as they are.");
        }
    }

    [Test]
    public async Task ASecondAttemptAtTheFinalRoundSendsTheSameRequest()
    {
        var requests = new List<string>();
        var adapter = RecordingAdapter(requests, OfferedTools(), [], TOOL_ROUND, Unusable(TEXT_BLOCK), ANSWER_ROUND);
        await RunToolRound(adapter);
        await Events(adapter, FINAL_INSTRUCTION);
        await Events(adapter, FINAL_INSTRUCTION);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(requests, Has.Count.EqualTo(3));
            Assert.That(requests[1], Does.Contain(FINAL_INSTRUCTION));
            Assert.That(requests[2], Is.EqualTo(requests[1]), "The instruction must not add up.");
        }
    }

    [Test]
    public async Task WithoutToolsThereIsNothingToForbid()
    {
        // Anthropic refuses a tool choice without tools:
        var requests = new List<string>();
        await Events(RecordingAdapter(requests, ANSWER_ROUND), FINAL_INSTRUCTION);

        Assert.That(requests[0], Does.Not.Contain("tool_choice").And.Not.Contain("\"tools\""));
    }

    [Test]
    public async Task TheLoopGetsTheFinalAnswerOnceTheToolCallsAreUsedUp()
    {
        //
        // The loop and the adapter together, from the first call to the answer after the last one.
        //
        var requests = new List<string>();
        var adapter = RecordingAdapter(requests, OfferedTools(), [], [..Enumerable.Repeat(TOOL_ROUND, ToolSelectionRules.MAX_TOOL_CALLS), ANSWER_ROUND]);
        var answer = new ContentText { InitialRemoteWait = true };
        var loop = new ToolCallingLoop(NullLogger<ToolCallingLoop>.Instance);
        await foreach (var chunk in loop.RunAsync(adapter, LoopContext()))
            answer.ApplyStreamChunk(chunk, "claude-test", 1);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(requests, Has.Count.EqualTo(ToolSelectionRules.MAX_TOOL_CALLS + 1));
            Assert.That(requests.SkipLast(1), Has.None.Contains("tool_choice"));
            Assert.That(ToolChoices(requests[^1]), Is.EqualTo(new[] { """{"type":"none"}""" }));
            Assert.That(requests[^1], Does.Contain(ToolSelectionRules.GetMaxToolCallsFinalResponseInstruction()));
            Assert.That(answer.Text, Is.EqualTo("It is sunny."));
        }
    }

    /// <summary>
    /// Every tool choice a request names, which must never be more than one.
    /// </summary>
    private static List<string> ToolChoices(string request)
    {
        using var json = JsonDocument.Parse(request);
        return json.RootElement.EnumerateObject().Where(property => property.NameEquals("tool_choice")).Select(property => property.Value.GetRawText()).ToList();
    }

    /// <summary>
    /// The tools a request offers: a single one, the web search which the rounds above call.
    /// </summary>
    private static ToolOffer OfferedTools() => ToolOffer.Direct([new(JsonSampleRequests.Tool(), null!)]);

    /// <summary>
    /// Runs a round which calls a tool, and records the call and its result, as the loop does it.
    /// </summary>
    private static async Task RunToolRound(AnthropicToolCallingAdapter adapter)
    {
        await Events(adapter);
        adapter.RecordAssistantTurn();
        adapter.RecordToolResult("toolu_1", "Sunny, 24 degrees.");
    }

    /// <summary>
    /// Builds the stream of an answer which failed its schema.
    /// </summary>
    /// <param name="blocks">The content blocks the answer holds.</param>
    private static string[] Unusable(params string[][] blocks) => [MESSAGE_START, ..blocks.SelectMany(block => block), SCHEMA_ENFORCEMENT_FAILED, MESSAGE_STOP];

    /// <summary>
    /// Runs the next round and returns all its events.
    /// </summary>
    /// <param name="adapter">The adapter which runs it.</param>
    /// <param name="finalResponseInstruction">The instruction of the final round, in which the model may call no more tools; null for every other round.</param>
    private static async Task<List<ToolCallingStreamEvent>> Events(AnthropicToolCallingAdapter adapter, string? finalResponseInstruction = null)
    {
        var events = new List<ToolCallingStreamEvent>();
        await foreach (var streamEvent in adapter.ExecuteRoundAsync(finalResponseInstruction, finalResponseInstruction is null))
            events.Add(streamEvent);

        return events;
    }

    /// <summary>
    /// A context which needs nothing of the application around it, cf. ToolCallingLoopTests.
    /// </summary>
    private static ToolCallingLoopContext LoopContext() => new()
    {
        ChatThread = new(),
        Offer = ToolOffer.EMPTY,
        ToolExecutor = new(null!, null!, null!, NullLogger<ToolExecutor>.Instance),
        Provider = new NoProvider(),
        CurrentAssistantContent = null,
        ProviderInstanceName = "Test provider",
        ProviderType = LLMProviders.ANTHROPIC,
        ModelId = "claude-test",
    };

    /// <summary>
    /// Runs the next round and returns the prompt of every usage it passed on.
    /// </summary>
    private static async Task<List<int>> Usages(AnthropicToolCallingAdapter adapter)
    {
        var usages = new List<int>();
        await foreach (var streamEvent in adapter.ExecuteRoundAsync(null, true))
            if (streamEvent.Delta is { Usage.IsKnown: true } delta)
                usages.Add(delta.Usage.PromptTokens);

        return usages;
    }

    /// <summary>
    /// Builds an adapter whose requests are answered by the given rounds, one after another.
    /// </summary>
    private static AnthropicToolCallingAdapter Adapter(params string[][] rounds) => RecordingAdapter([], rounds);

    /// <summary>
    /// Builds an adapter whose requests are answered by the given rounds, one after another, and kept as they are sent.
    /// </summary>
    /// <param name="requests">Gets the JSON of every request.</param>
    /// <param name="rounds">The payloads of each round.</param>
    private static AnthropicToolCallingAdapter RecordingAdapter(List<string> requests, params string[][] rounds) => RecordingAdapter(requests, ToolOffer.EMPTY, [], rounds);

    /// <summary>
    /// Builds an adapter which offers tools, and whose requests are answered and kept in the same way.
    /// </summary>
    /// <param name="requests">Gets the JSON of every request.</param>
    /// <param name="offer">The tools of the conversation.</param>
    /// <param name="apiParameters">The additional API parameters from the settings of the provider.</param>
    /// <param name="rounds">The payloads of each round.</param>
    private static AnthropicToolCallingAdapter RecordingAdapter(List<string> requests, ToolOffer offer, Dictionary<string, object> apiParameters, params string[][] rounds)
    {
        var nextRound = 0;
        return new(new Model("claude-test", null), ModelProfile.UNKNOWN, [new TextMessage("How is the weather?", "user")], "You are a helpful assistant.", 1024, apiParameters, offer, (request, streamEnd, token) =>
        {
            requests.Add(JsonSerializer.Serialize(request, ProviderJsonOptions.OPTIONS));
            return ScriptedStream.Lines(rounds[nextRound++], streamEnd, token);
        }, new AnthropicStrictToolRefusals(), NullLogger.Instance);
    }
}