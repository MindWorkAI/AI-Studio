using System.Text.Json;

using AIStudio.Models;
using AIStudio.Provider;
using AIStudio.Provider.OpenAI;
using AIStudio.Tests.Serialization;
using AIStudio.Tools.ToolCallingSystem;

namespace AIStudio.Tests.Provider.ToolCalling;

/// <summary>
/// Checks what a round of a tool calling conversation with the Responses API passes on about its cost, and that the
/// final round leaves the conversation unchanged.
/// </summary>
/// <remarks>
/// Every round is a request of its own, and every one of them states at its end what it cost -- as
/// long as OpenAI ran no hosted tool in it. Which round describes the conversation is the tool
/// calling loop's decision, checked in ToolCallingLoopTests.
/// </remarks>
[TestFixture]
public sealed class ResponsesToolCallingAdapterTests
{
    private const string FINAL_INSTRUCTION = "No more tools are available. Provide the best possible final answer.";

    /// <summary>
    /// A round which thinks and then calls a tool.
    /// </summary>
    private static readonly string[] TOOL_ROUND =
    [
        """{"type":"response.completed","response":{"id":"resp_1","model":"gpt-5","output":[{"type":"reasoning","id":"rs_1","encrypted_content":"c3ludGhldGlj","summary":[]},{"type":"function_call","call_id":"call_1","name":"web_search","arguments":"{\"query\":\"weather\"}"}],"usage":{"input_tokens":1200,"output_tokens":20}}}""",
    ];

    /// <summary>
    /// A round which answers.
    /// </summary>
    private static readonly string[] ANSWER_ROUND =
    [
        """{"type":"response.output_text.delta","delta":"It is sunny."}""",
        """{"type":"response.completed","response":{"id":"resp_2","model":"gpt-5","output":[{"type":"message","role":"assistant","content":[{"type":"output_text","text":"It is sunny."}]}],"usage":{"input_tokens":9800,"output_tokens":30}}}""",
    ];

    [Test]
    public async Task EveryRoundPassesOnWhatItsRequestCost()
    {
        var adapter = Adapter(
        [
            """{"type":"response.output_item.done","output_index":0,"item":{"type":"function_call","call_id":"call_1","name":"web_search","arguments":"{\"query\":\"weather\"}"}}""",
            """{"type":"response.completed","response":{"id":"resp_1","model":"gpt-5","output":[{"type":"function_call","call_id":"call_1","name":"web_search","arguments":"{\"query\":\"weather\"}"}],"usage":{"input_tokens":1200,"output_tokens":20}}}""",
        ],
        [
            """{"type":"response.output_text.delta","delta":"It is sunny."}""",
            """{"type":"response.completed","response":{"id":"resp_2","model":"gpt-5","output":[{"type":"message","role":"assistant","content":[{"type":"output_text","text":"It is sunny."}]}],"usage":{"input_tokens":9800,"output_tokens":30}}}""",
        ]);

        var firstRound = await Usages(adapter);

        //
        // What the loop does between two rounds: the model's turn and the tool's result become part
        // of the next request.
        //
        adapter.RecordAssistantTurn();
        adapter.RecordToolResult("call_1", "Sunny, 24 degrees.");

        var secondRound = await Usages(adapter);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(firstRound, Is.EqualTo(new[] { 1200 }), "The first round states the conversation up to the question.");
            Assert.That(secondRound, Is.EqualTo(new[] { 9800 }), "The second round states its own request.");
        }
    }

    [Test]
    public async Task ARoundWithAHostedWebSearchPassesOnNothingButItsText()
    {
        var adapter = Adapter(
        [
            """{"type":"response.output_text.delta","delta":"It is sunny."}""",
            """{"type":"response.completed","response":{"id":"resp_1","model":"gpt-5","output":[{"type":"web_search_call","id":"ws_1","status":"completed"},{"type":"message","role":"assistant","content":[{"type":"output_text","text":"It is sunny."}]}],"usage":{"input_tokens":12000,"output_tokens":30}}}""",
        ]);

        var usages = new List<int>();
        var written = new List<string>();
        await foreach (var streamEvent in adapter.ExecuteRoundAsync(null, true))
        {
            if (streamEvent.Delta is not { } delta)
                continue;

            if (delta.Usage.IsKnown)
                usages.Add(delta.Usage.PromptTokens);

            if (delta.Content.Length > 0)
                written.Add(delta.Content);
        }

        using (Assert.EnterMultipleScope())
        {
            Assert.That(usages, Is.Empty, "What the search found is part of the number, and no later request carries it.");
            Assert.That(written, Is.EqualTo(new[] { "It is sunny." }), "The answer itself goes out as always.");
        }
    }

    [Test]
    public async Task ARoundWhoseStreamWasCutOffEndsWithoutAnOutcome()
    {
        //
        // A reasoning model stopped before its first word, or a connection which broke while it was thinking: its
        // reasoning item is finished, and nothing else is. Built from that item, the round would have neither text
        // nor calls, and the loop would report a model which said nothing:
        //
        string[] thinking = ["""{"type":"response.output_item.done","output_index":0,"item":{"type":"reasoning","id":"rs_1","summary":[]}}"""];

        using (Assert.EnterMultipleScope())
        {
            Assert.That(await ScriptedStream.RoundCompletesAsync(Adapter([..thinking, ScriptedStream.CUT_OFF])), Is.False, "A stream which was cut off is a failed round, not a silent one.");
            Assert.That(await ScriptedStream.RoundCompletesAsync(Adapter(thinking)), Is.True, "The same stream, closed by the provider, completes the round from its items, as for a gateway which never sends the closing event.");
        }
    }

    [Test]
    public async Task TheFinalRoundOnlyAddsToTheRequestBefore()
    {
        //
        // The reasoning of the round before goes back as well, and newer models drop it without a word once the tools or
        // an earlier message changed. So the request before has to be found in the final one, part by part.
        //
        var requests = new List<string>();
        var adapter = RecordingAdapter(requests, [], TOOL_ROUND, TOOL_ROUND, ANSWER_ROUND);
        await RunToolRound(adapter);
        await RunToolRound(adapter);
        await RunFinalRound(adapter);

        using var requestBefore = JsonDocument.Parse(requests[1]);
        using var finalRequest = JsonDocument.Parse(requests[2]);
        var before = requestBefore.RootElement;
        var final = finalRequest.RootElement;
        var inputBefore = before.GetProperty("input").EnumerateArray().Select(item => item.GetRawText()).ToList();
        var finalInput = final.GetProperty("input").EnumerateArray().Select(item => item.GetRawText()).ToList();

        using (Assert.EnterMultipleScope())
        {
            Assert.That(final.GetProperty("tools").GetRawText(), Is.EqualTo(before.GetProperty("tools").GetRawText()));
            Assert.That(final.GetProperty("tools").GetArrayLength(), Is.EqualTo(1));
            Assert.That(finalInput.Take(inputBefore.Count), Is.EqualTo(inputBefore));
            Assert.That(before.TryGetProperty("tool_choice", out _), Is.False, "As long as the model may call tools, the choice is its own.");
            Assert.That(final.GetProperty("tool_choice").GetString(), Is.EqualTo("none"));
        }

        // What is new: the reasoning and the call of the model, the result, and behind them the instruction:
        var added = finalInput.Skip(inputBefore.Count).ToList();
        Assert.That(added, Has.Count.EqualTo(4));
        using (Assert.EnterMultipleScope())
        {
            Assert.That(added[0], Does.Contain("\"reasoning\""), "Without the reasoning, this test would check nothing.");
            Assert.That(added[1], Does.Contain("\"function_call\""));
            Assert.That(added[2], Does.Contain("\"function_call_output\""));
            Assert.That(added[3], Does.Contain(FINAL_INSTRUCTION).And.Contains("\"developer\""), "In the role of the system prompt.");
        }
    }

    [Test]
    public async Task TheToolChoiceOfTheProviderSettingsHoldsUntilTheFinalRound()
    {
        // Next to ours, the final request would name the tool choice of the additional API parameters twice:
        var requests = new List<string>();
        var apiParameters = new Dictionary<string, object> { ["tool_choice"] = "auto", ["top_logprobs"] = 2 };
        var adapter = RecordingAdapter(requests, apiParameters, TOOL_ROUND, ANSWER_ROUND);
        await RunToolRound(adapter);
        await RunFinalRound(adapter);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(ToolChoices(requests[0]), Is.EqualTo(new[] { "auto" }));
            Assert.That(ToolChoices(requests[1]), Is.EqualTo(new[] { "none" }));
            Assert.That(requests[1], Does.Contain("\"top_logprobs\":2"), "The other parameters stay.");
            Assert.That(apiParameters, Has.Count.EqualTo(2), "The parameters of the caller stay as they are.");
        }
    }

    [Test]
    public async Task ASecondAttemptAtTheFinalRoundSendsTheSameRequest()
    {
        var requests = new List<string>();
        var adapter = RecordingAdapter(requests, [], TOOL_ROUND, ANSWER_ROUND, ANSWER_ROUND);
        await RunToolRound(adapter);
        await RunFinalRound(adapter);
        await RunFinalRound(adapter);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(requests[1], Does.Contain(FINAL_INSTRUCTION));
            Assert.That(requests[2], Is.EqualTo(requests[1]), "The instruction must not add up.");
        }
    }

    /// <summary>
    /// Every tool choice a request names, which must never be more than one.
    /// </summary>
    private static List<string?> ToolChoices(string request)
    {
        using var json = JsonDocument.Parse(request);
        return json.RootElement.EnumerateObject().Where(property => property.NameEquals("tool_choice")).Select(property => property.Value.GetString()).ToList();
    }

    /// <summary>
    /// Runs a round which calls a tool, and records the call and its result, as the loop does it.
    /// </summary>
    private static async Task RunToolRound(ResponsesToolCallingAdapter adapter)
    {
        await foreach (var _ in adapter.ExecuteRoundAsync(null, true))
        {
        }

        adapter.RecordAssistantTurn();
        adapter.RecordToolResult("call_1", "Sunny, 24 degrees.");
    }

    /// <summary>
    /// Runs the round after the limit, in which the model may call no more tools.
    /// </summary>
    private static async Task RunFinalRound(ResponsesToolCallingAdapter adapter)
    {
        await foreach (var _ in adapter.ExecuteRoundAsync(FINAL_INSTRUCTION, false))
        {
        }
    }

    /// <summary>
    /// Runs the next round and returns the prompt of every usage it passed on.
    /// </summary>
    private static async Task<List<int>> Usages(ResponsesToolCallingAdapter adapter)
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
    private static ResponsesToolCallingAdapter Adapter(params string[][] rounds)
    {
        var nextRound = 0;
        return new(new Model("gpt-5", null), ModelProfile.UNKNOWN, [], new Dictionary<string, object>(), ToolOffer.EMPTY, (_, streamEnd, token) => ScriptedStream.Lines(rounds[nextRound++], streamEnd, token));
    }

    /// <summary>
    /// Builds an adapter of a conversation with a tool, whose requests are answered by the given rounds, one after another,
    /// and kept as they are sent.
    /// </summary>
    /// <param name="requests">Gets the JSON of every request.</param>
    /// <param name="apiParameters">The additional API parameters from the settings of the provider.</param>
    /// <param name="rounds">The payloads of each round.</param>
    private static ResponsesToolCallingAdapter RecordingAdapter(List<string> requests, Dictionary<string, object> apiParameters, params string[][] rounds) => RecordingAdapter(requests, ModelProfile.UNKNOWN, ToolOffer.Direct([new(JsonSampleRequests.Tool(), null!)]), apiParameters, rounds);

    /// <summary>
    /// Builds an adapter of a conversation with the given tools, whose requests are answered by the given rounds, one after
    /// another, and kept as they are sent.
    /// </summary>
    /// <param name="requests">Gets the JSON of every request.</param>
    /// <param name="modelProfile">What is known about the model.</param>
    /// <param name="offer">The tools of the conversation. The adapter only reads how they are defined and never runs one.</param>
    /// <param name="apiParameters">The additional API parameters from the settings of the provider.</param>
    /// <param name="rounds">The payloads of each round.</param>
    private static ResponsesToolCallingAdapter RecordingAdapter(List<string> requests, ModelProfile modelProfile, ToolOffer offer, Dictionary<string, object> apiParameters, params string[][] rounds)
    {
        var nextRound = 0;
        List<object> baseInput = [new TextMessage("You are a helpful assistant.", "developer"), new TextMessage("How is the weather?", "user")];

        return new(new Model("gpt-5", null), modelProfile, baseInput, apiParameters, offer, (request, streamEnd, token) =>
        {
            requests.Add(JsonSerializer.Serialize(request, ProviderJsonOptions.OPTIONS));
            return ScriptedStream.Lines(rounds[nextRound++], streamEnd, token);
        });
    }
}