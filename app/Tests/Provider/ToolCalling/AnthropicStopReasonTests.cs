using System.Text.Json;

using AIStudio.Chat;
using AIStudio.Models;
using AIStudio.Provider;
using AIStudio.Provider.Anthropic;
using AIStudio.Provider.OpenAI;
using AIStudio.Tools.ToolCallingSystem;

using Microsoft.Extensions.Logging.Abstractions;

namespace AIStudio.Tests.Provider.ToolCalling;

/// <summary>
/// Checks what becomes of an answer which Claude did not finish, with and without tools.
/// </summary>
/// <remarks>
/// The streams are made up after the documentation of Anthropic, since nobody can make a model decline on demand. An
/// answer which failed its schema has tests of its own, see AnthropicToolCallingAdapterTests.
/// </remarks>
[TestFixture]
public sealed class AnthropicStopReasonTests
{
    private const string TEXT = "Let me look that up.";
    private const string EXPLANATION = "This request was declined because of the usage policy, ä ß 日本.";
    private const string MESSAGE_START = """{"type":"message_start","message":{"id":"msg_1","type":"message","role":"assistant","content":[],"usage":{"input_tokens":1200,"output_tokens":1}}}""";
    private const string MESSAGE_STOP = """{"type":"message_stop"}""";

    private static readonly string[] TEXT_BLOCK =
    [
        """{"type":"content_block_start","index":0,"content_block":{"type":"text","text":""}}""",
        """{"type":"content_block_delta","index":0,"delta":{"type":"text_delta","text":"Let me look "}}""",
        """{"type":"content_block_delta","index":0,"delta":{"type":"text_delta","text":"that up."}}""",
        """{"type":"content_block_stop","index":0}""",
    ];

    private static readonly string[] CLOSED_TOOL_USE =
    [
        """{"type":"content_block_start","index":1,"content_block":{"type":"tool_use","id":"toolu_1","name":"web_search","input":{}}}""",
        """{"type":"content_block_delta","index":1,"delta":{"type":"input_json_delta","partial_json":"{\"query\":\"weather\"}"}}""",
        """{"type":"content_block_stop","index":1}""",
    ];

    private static readonly string[] OPEN_TOOL_USE =
    [
        """{"type":"content_block_start","index":1,"content_block":{"type":"tool_use","id":"toolu_1","name":"web_search","input":{}}}""",
        """{"type":"content_block_delta","index":1,"delta":{"type":"input_json_delta","partial_json":"{\"query\":\"wea"}}""",
    ];

    private static readonly string[] THINKING_BLOCK =
    [
        """{"type":"content_block_start","index":0,"content_block":{"type":"thinking","thinking":"","signature":""}}""",
        """{"type":"content_block_delta","index":0,"delta":{"type":"thinking_delta","thinking":"Hmm."}}""",
    ];

    [Test]
    public async Task NoToolRunsUnlessClaudeAskedForItAtTheEnd(
        [Values("max_tokens", "model_context_window_exceeded", "refusal", "pause_turn", "server_timeout", "a_reason_of_tomorrow", "end_turn", "stop_sequence")] string stopReason,
        [Values] bool isCallComplete)
    {
        var requests = new List<string>();
        var answer = await ScriptedAnswer.WithToolsAsync(Adapter(requests, Message(stopReason, TEXT_BLOCK, isCallComplete ? CLOSED_TOOL_USE : OPEN_TOOL_USE)));

        using (Assert.EnterMultipleScope())
        {
            Assert.That(requests, Has.Count.EqualTo(1), "A call which ran, or was refused, would send its result in a second request.");
            Assert.That(answer.EarlyEnd?.LeftOutToolCalls, Is.True);
        }
    }

    [TestCase("max_tokens", EarlyAnswerEndReason.OUTPUT_LIMIT)]
    [TestCase("model_context_window_exceeded", EarlyAnswerEndReason.CONTEXT_WINDOW)]
    [TestCase("pause_turn", EarlyAnswerEndReason.OTHER)]
    [TestCase("a_reason_of_tomorrow", EarlyAnswerEndReason.OTHER)]
    public async Task TheTextOfAnIncompleteAnswerStays(string stopReason, EarlyAnswerEndReason expected)
    {
        foreach (var answer in await WithAndWithoutTools(Message(stopReason, TEXT_BLOCK)))
        {
            using (Assert.EnterMultipleScope())
            {
                Assert.That(answer.Text, Is.EqualTo(TEXT));
                Assert.That(answer.EarlyEnd?.Reason, Is.EqualTo(expected));
                Assert.That(answer.EarlyEnd?.ProviderReason, Is.EqualTo(stopReason));
                Assert.That(answer.EarlyEnd?.LeftOutToolCalls, Is.False);
                Assert.That(answer.EndedWithoutAnswer, Is.False);
            }
        }
    }

    [Test]
    public async Task AnAnswerWhichNeverGotToItsFirstWordSaysWhy()
    {
        // The thinking counts towards the maximum length as well:
        foreach (var answer in await WithAndWithoutTools(Message("max_tokens", THINKING_BLOCK)))
        {
            using (Assert.EnterMultipleScope())
            {
                Assert.That(answer.Text, Is.Empty);
                Assert.That(answer.EarlyEnd?.Reason, Is.EqualTo(EarlyAnswerEndReason.OUTPUT_LIMIT));
                Assert.That(answer.EndedWithoutAnswer, Is.True);
            }
        }
    }

    [Test]
    public async Task ARefusalTakesBackItsTextAndExplainsItself([Values] bool beforeTheText)
    {
        var refusal = Refusal($$"""{"type":"refusal","category":"cyber","explanation":"{{EXPLANATION}}"}""", beforeTheText ? [] : [TEXT_BLOCK]);
        foreach (var answer in await WithAndWithoutTools(refusal))
        {
            using (Assert.EnterMultipleScope())
            {
                Assert.That(answer.Text, Is.Empty);
                Assert.That(answer.EndedWithoutAnswer, Is.True);
                Assert.That(answer.EarlyEnd?.Reason, Is.EqualTo(EarlyAnswerEndReason.REFUSAL));
                Assert.That(answer.EarlyEnd?.Explanation, Is.EqualTo(EXPLANATION));
                Assert.That(answer.EarlyEnd?.ProviderReason, Is.EqualTo("refusal/cyber"), "The kind of policy helps whoever reads the log.");
            }
        }
    }

    [TestCase("null")]
    [TestCase("""{"type":"refusal","category":null,"explanation":null}""")]
    [TestCase("""{"type":"refusal","category":"a_policy_of_tomorrow","explanation":"","recommended_model":"claude-test","something_new":{"a":1}}""")]
    public async Task ARefusalWithoutAnExplanationIsStillOne(string details)
    {
        foreach (var answer in await WithAndWithoutTools(Refusal(details, TEXT_BLOCK)))
        {
            using (Assert.EnterMultipleScope())
            {
                Assert.That(answer.Text, Is.Empty);
                Assert.That(answer.EarlyEnd?.Reason, Is.EqualTo(EarlyAnswerEndReason.REFUSAL));
                Assert.That(answer.EarlyEnd?.Explanation, Is.Empty);
            }
        }
    }

    [Test]
    public async Task ARefusalTakesBackWhatWaitedForTheEndAsWell()
    {
        //
        // The text ends with what might have become a marker of thinking. It goes out only once the stream ended, when
        // the reason is known already:
        //
        string[] heldBack =
        [
            """{"type":"content_block_start","index":0,"content_block":{"type":"text","text":""}}""",
            """{"type":"content_block_delta","index":0,"delta":{"type":"text_delta","text":" <thi"}}""",
        ];

        foreach (var answer in await WithAndWithoutTools(Refusal("null", heldBack)))
            Assert.That(answer.Text, Is.Empty);

        foreach (var answer in await WithAndWithoutTools(Message("max_tokens", heldBack)))
            Assert.That(answer.Text, Is.EqualTo(" <thi"), "Any other early end keeps it.");
    }

    [TestCase("end_turn")]
    [TestCase("stop_sequence")]
    [TestCase(null)]
    public async Task AFinishedAnswerGetsNoNotice(string? stopReason)
    {
        foreach (var answer in await WithAndWithoutTools(Message(stopReason, TEXT_BLOCK)))
        {
            using (Assert.EnterMultipleScope())
            {
                Assert.That(answer.Text, Is.EqualTo(TEXT));
                Assert.That(answer.EarlyEnd, Is.Null);
                Assert.That(answer.EndedWithoutAnswer, Is.False);
            }
        }
    }

    [TestCase("tool_use")]
    [TestCase(null)]
    public async Task ACallStillRunsWhenClaudeAskedForIt(string? stopReason)
    {
        // A gateway may leave the reason out, which says nothing about the call:
        var requests = new List<string>();
        var answer = await ScriptedAnswer.WithToolsAsync(Adapter(requests, Message(stopReason, CLOSED_TOOL_USE), Message("end_turn", TEXT_BLOCK)));

        using (Assert.EnterMultipleScope())
        {
            Assert.That(requests, Has.Count.EqualTo(2));
            Assert.That(requests[1], Does.Contain("toolu_1"));
            Assert.That(answer.EarlyEnd, Is.Null);
        }
    }

    /// <summary>
    /// Reads the same stream once as a round with tools and once as a request without tools.
    /// </summary>
    private static async Task<IReadOnlyList<ContentText>> WithAndWithoutTools(string[] stream) =>
    [
        await ScriptedAnswer.WithToolsAsync(Adapter([], stream)),
        await ScriptedAnswer.WithoutToolsAsync<ResponseStreamLine, NoChatCompletionAnnotationStreamLine>(stream),
    ];

    private static string[] Message(string? stopReason, params string[][] blocks) =>
    [
        MESSAGE_START,
        ..blocks.SelectMany(block => block),
        $$$"""{"type":"message_delta","delta":{"stop_reason":{{{(stopReason is null ? "null" : $"\"{stopReason}\"")}}},"stop_sequence":null,"stop_details":null},"usage":{"output_tokens":20}}""",
        MESSAGE_STOP,
    ];

    private static string[] Refusal(string details, params string[][] blocks) =>
    [
        MESSAGE_START,
        ..blocks.SelectMany(block => block),
        $$$"""{"type":"message_delta","delta":{"stop_reason":"refusal","stop_sequence":null,"stop_details":{{{details}}}},"usage":{"output_tokens":20}}""",
        MESSAGE_STOP,
    ];

    /// <summary>
    /// Builds an adapter whose requests are answered by the given streams, one after another.
    /// </summary>
    /// <param name="requests">Gets the JSON of every request.</param>
    /// <param name="rounds">The payloads of each round.</param>
    private static AnthropicToolCallingAdapter Adapter(List<string> requests, params string[][] rounds) => new(
        new Model("claude-test", null),
        ModelProfile.UNKNOWN,
        [new TextMessage("How is the weather?", "user")],
        "You are a helpful assistant.",
        1024,
        new Dictionary<string, object>(),
        ToolOffer.EMPTY,
        (request, streamEnd, token) =>
        {
            requests.Add(JsonSerializer.Serialize(request, ProviderJsonOptions.OPTIONS));
            return ScriptedStream.Lines(rounds[requests.Count - 1], streamEnd, token);
        },
        new AnthropicStrictToolRefusals(),
        NullLogger.Instance);
}