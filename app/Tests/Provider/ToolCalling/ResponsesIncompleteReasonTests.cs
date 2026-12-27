using System.Text.Json;

using AIStudio.Chat;
using AIStudio.Models;
using AIStudio.Provider;
using AIStudio.Provider.OpenAI;
using AIStudio.Tools.ToolCallingSystem;

namespace AIStudio.Tests.Provider.ToolCalling;

/// <summary>
/// Checks what becomes of an answer which the Responses API ended as incomplete, with and without tools.
/// </summary>
/// <remarks>
/// The streams are made up after the types of OpenAI's Python SDK. A response which failed raises an error before it
/// reaches the code tested here.
/// </remarks>
[TestFixture]
public sealed class ResponsesIncompleteReasonTests
{
    private const string TEXT = "Let me look that up.";
    private const string MESSAGE = """{"type":"message","role":"assistant","status":"incomplete","content":[{"type":"output_text","text":"Let me look that up."}]}""";
    private const string COMPLETE_CALL = """{"type":"function_call","call_id":"call_1","name":"web_search","arguments":"{\"query\":\"weather\"}","status":"completed"}""";
    private const string CUT_OFF_CALL = """{"type":"function_call","call_id":"call_1","name":"web_search","arguments":"{\"query\":\"wea","status":"incomplete"}""";
    private const string REASONING = """{"type":"reasoning","id":"rs_1","summary":[]}""";

    private static readonly string[] TEXT_LINES =
    [
        """{"type":"response.output_text.delta","delta":"Let me look "}""",
        """{"type":"response.output_text.delta","delta":"that up."}""",
    ];

    [TestCase("max_output_tokens", EarlyAnswerEndReason.OUTPUT_LIMIT)]
    [TestCase("content_filter", EarlyAnswerEndReason.CONTENT_FILTER)]
    [TestCase("max_messages", EarlyAnswerEndReason.OTHER)]
    [TestCase("steered", EarlyAnswerEndReason.OTHER)]
    [TestCase("reasoning_deadline_exceeded", EarlyAnswerEndReason.OTHER)]
    [TestCase("a_reason_of_tomorrow", EarlyAnswerEndReason.OTHER)]
    public async Task AnIncompleteAnswerKeepsItsTextAndRunsNoTool(string reason, EarlyAnswerEndReason expected)
    {
        foreach (var answer in await WithAndWithoutTools([..TEXT_LINES, Incomplete(Details(reason), MESSAGE)]))
        {
            using (Assert.EnterMultipleScope())
            {
                Assert.That(answer.Text, Is.EqualTo(TEXT));
                Assert.That(answer.EarlyEnd?.Reason, Is.EqualTo(expected));
                Assert.That(answer.EarlyEnd?.ProviderReason, Is.EqualTo(reason));
                Assert.That(answer.EarlyEnd?.LeftOutToolCalls, Is.False);
                Assert.That(answer.EndedWithoutAnswer, Is.False);
            }
        }

        foreach (var call in new[] { COMPLETE_CALL, CUT_OFF_CALL })
        {
            var requests = new List<string>();
            var answer = await ScriptedAnswer.WithToolsAsync(Adapter(requests, [..TEXT_LINES, ItemDone(call), Incomplete(Details(reason), MESSAGE, call)]));

            using (Assert.EnterMultipleScope())
            {
                Assert.That(requests, Has.Count.EqualTo(1), "A call which ran, or was refused, would send its result in a second request.");
                Assert.That(answer.EarlyEnd?.Reason, Is.EqualTo(expected));
                Assert.That(answer.EarlyEnd?.LeftOutToolCalls, Is.True);
                Assert.That(answer.Text, Is.EqualTo(TEXT));
            }
        }
    }

    [Test]
    public async Task AnAnswerWhichNeverGotToItsFirstWordSaysWhy()
    {
        // The reasoning counts towards the maximum length as well:
        foreach (var answer in await WithAndWithoutTools(Incomplete(Details("max_output_tokens"), REASONING)))
        {
            using (Assert.EnterMultipleScope())
            {
                Assert.That(answer.Text, Is.Empty);
                Assert.That(answer.EarlyEnd?.Reason, Is.EqualTo(EarlyAnswerEndReason.OUTPUT_LIMIT));
                Assert.That(answer.EndedWithoutAnswer, Is.True);
            }
        }
    }

    [TestCase("""{"type":"response.incomplete","response":{"id":"resp_1","status":"incomplete","incomplete_details":null,"output":[]}}""", TestName = "No details")]
    [TestCase("""{"type":"response.incomplete"}""", TestName = "No response")]
    [TestCase("""{"type":"response.incomplete","response":"something else"}""", TestName = "A response nobody can read")]
    [TestCase("""{"type":"response.completed","response":{"id":"resp_1","status":"incomplete","output":[]}}""", TestName = "A gateway which closes every stream alike")]
    public async Task AnIncompleteResponseWithoutAReasonIsStillOne(string closingLine)
    {
        foreach (var answer in await WithAndWithoutTools([..TEXT_LINES, closingLine]))
        {
            using (Assert.EnterMultipleScope())
            {
                Assert.That(answer.Text, Is.EqualTo(TEXT));
                Assert.That(answer.EarlyEnd?.Reason, Is.EqualTo(EarlyAnswerEndReason.OTHER));
                Assert.That(answer.EarlyEnd?.ProviderReason, Is.EqualTo("incomplete"));
            }
        }

        // The finished items stand in for a closing event which says nothing, and their calls must not run either:
        var requests = new List<string>();
        await ScriptedAnswer.WithToolsAsync(Adapter(requests, [ItemDone(COMPLETE_CALL), closingLine]));
        Assert.That(requests, Has.Count.EqualTo(1));
    }

    [Test]
    public async Task ACompleteAnswerRunsItsToolsAndGetsNoNotice([Values] bool closingEventComes)
    {
        // Some gateways never send the closing event, which says nothing about the calls:
        string[] firstRound = [ItemDone(COMPLETE_CALL), ..closingEventComes ? [Completed(COMPLETE_CALL)] : Array.Empty<string>()];
        string[] secondRound = [..TEXT_LINES, Completed(MESSAGE.Replace("incomplete", "completed", StringComparison.Ordinal))];

        var requests = new List<string>();
        var withTools = await ScriptedAnswer.WithToolsAsync(Adapter(requests, firstRound, secondRound));
        var withoutTools = await ScriptedAnswer.WithoutToolsByResponsesAsync(secondRound);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(requests, Has.Count.EqualTo(2));
            Assert.That(requests[^1], Does.Contain("function_call_output"));
            Assert.That(withTools.Text, Is.EqualTo(TEXT));
            Assert.That(withTools.EarlyEnd, Is.Null);
            Assert.That(withoutTools.Text, Is.EqualTo(TEXT));
            Assert.That(withoutTools.EarlyEnd, Is.Null);
        }
    }

    [Test]
    public async Task AnIncompleteResponseStatesItsUsageAsWell()
    {
        string[] stream = [..TEXT_LINES, Incomplete(Details("max_output_tokens"), MESSAGE)];
        foreach (var answer in await WithAndWithoutTools(stream))
            Assert.That(answer.ReportedUsage?.PromptTokens, Is.EqualTo(1200));
    }

    /// <summary>
    /// Reads the same stream once as a round with tools and once as a request without tools.
    /// </summary>
    private static async Task<IReadOnlyList<ContentText>> WithAndWithoutTools(params string[] stream) =>
    [
        await ScriptedAnswer.WithToolsAsync(Adapter([], stream)),
        await ScriptedAnswer.WithoutToolsByResponsesAsync(stream),
    ];

    private static string ItemDone(string item) => $$$"""{"type":"response.output_item.done","output_index":0,"item":{{{item}}}}""";

    private static string Details(string reason) => $$"""{"reason":"{{reason}}"}""";

    private static string Incomplete(string details, params string[] output) => Closing("incomplete", details, output);

    private static string Completed(params string[] output) => Closing("completed", "null", output);

    private static string Closing(string status, string details, string[] output) =>
        $$$"""{"type":"response.{{{status}}}","response":{"id":"resp_1","model":"test-model","status":"{{{status}}}","incomplete_details":{{{details}}},"output":[{{{string.Join(',', output)}}}],"usage":{"input_tokens":1200,"output_tokens":20} } }""";

    /// <summary>
    /// Builds an adapter whose requests are answered by the given streams, one after another.
    /// </summary>
    /// <param name="requests">Gets the JSON of every request.</param>
    /// <param name="rounds">The payloads of each round.</param>
    private static ResponsesToolCallingAdapter Adapter(List<string> requests, params string[][] rounds) => new(
        new Model("test-model", null),
        ModelProfile.UNKNOWN,
        [],
        new Dictionary<string, object>(),
        ToolOffer.EMPTY,
        (request, streamEnd, token) =>
        {
            requests.Add(JsonSerializer.Serialize(request, ProviderJsonOptions.OPTIONS));
            return ScriptedStream.Lines(rounds[requests.Count - 1], streamEnd, token);
        });
}