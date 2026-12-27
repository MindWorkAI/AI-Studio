using System.Text.Json;

using AIStudio.Chat;
using AIStudio.Provider;
using AIStudio.Provider.OpenAI;
using AIStudio.Tools.ToolCallingSystem;

using Microsoft.Extensions.Logging.Abstractions;

using FireworksStreamLine = AIStudio.Provider.Fireworks.ResponseStreamLine;
using PerplexityStreamLine = AIStudio.Provider.Perplexity.ResponseStreamLine;

namespace AIStudio.Tests.Provider.ToolCalling;

/// <summary>
/// Checks what becomes of an answer which a provider of the Chat Completions API did not finish, with and without tools.
/// </summary>
/// <remarks>
/// The streams are made up, since hardly any of these reasons can be brought about on demand. Where the values come
/// from is stated in ChatCompletionFinishReason.
/// </remarks>
[TestFixture]
public sealed class ChatCompletionFinishReasonTests
{
    private const string TEXT = "Let me look that up.";
    private const string USAGE = """{"choices":[],"usage":{"prompt_tokens":1200,"completion_tokens":20}}""";
    private const string DONE = "[DONE]";

    private static readonly string[] TEXT_LINES =
    [
        """{"choices":[{"index":0,"delta":{"role":"assistant","content":"Let me look "},"finish_reason":null}]}""",
        """{"choices":[{"index":0,"delta":{"content":"that up."},"finish_reason":null}]}""",
    ];

    private static readonly string[] COMPLETE_CALL =
    [
        """{"choices":[{"index":0,"delta":{"tool_calls":[{"index":0,"id":"call_1","type":"function","function":{"name":"web_search","arguments":"{\"query\":\"weather\"}"}}]},"finish_reason":null}]}""",
    ];

    private static readonly string[] CUT_OFF_CALL =
    [
        """{"choices":[{"index":0,"delta":{"tool_calls":[{"index":0,"id":"call_1","type":"function","function":{"name":"web_search","arguments":"{\"query\":\"wea"}}]},"finish_reason":null}]}""",
    ];

    [TestCase("length", EarlyAnswerEndReason.OUTPUT_LIMIT)]
    [TestCase("model_length", EarlyAnswerEndReason.CONTEXT_WINDOW)]
    [TestCase("model_context_window_exceeded", EarlyAnswerEndReason.CONTEXT_WINDOW)]
    [TestCase("content_filter", EarlyAnswerEndReason.CONTENT_FILTER)]
    [TestCase("sensitive", EarlyAnswerEndReason.CONTENT_FILTER)]
    [TestCase("error", EarlyAnswerEndReason.OTHER)]
    [TestCase("insufficient_system_resource", EarlyAnswerEndReason.OTHER)]
    [TestCase("network_error", EarlyAnswerEndReason.OTHER)]
    [TestCase("aborted", EarlyAnswerEndReason.OTHER)]
    [TestCase("abort", EarlyAnswerEndReason.OTHER)]
    [TestCase("repetition", EarlyAnswerEndReason.OTHER)]
    [TestCase("MALFORMED_FUNCTION_CALL", EarlyAnswerEndReason.OTHER)]
    public async Task AnIncompleteAnswerKeepsItsTextAndRunsNoTool(string finishReason, EarlyAnswerEndReason expected)
    {
        foreach (var answer in await WithAndWithoutTools(Answer(finishReason, TEXT_LINES)))
        {
            using (Assert.EnterMultipleScope())
            {
                Assert.That(answer.Text, Is.EqualTo(TEXT));
                Assert.That(answer.EarlyEnd?.Reason, Is.EqualTo(expected));
                Assert.That(answer.EarlyEnd?.ProviderReason, Is.EqualTo(finishReason));
                Assert.That(answer.EarlyEnd?.LeftOutToolCalls, Is.False);
                Assert.That(answer.EndedWithoutAnswer, Is.False);
            }
        }

        foreach (var call in new[] { COMPLETE_CALL, CUT_OFF_CALL })
        {
            var requests = new List<string>();
            var answer = await ScriptedAnswer.WithToolsAsync(Adapter(requests, Answer(finishReason, TEXT_LINES, call)));

            using (Assert.EnterMultipleScope())
            {
                Assert.That(requests, Has.Count.EqualTo(1), "A call which ran, or was refused, would send its result in a second request.");
                Assert.That(answer.EarlyEnd?.Reason, Is.EqualTo(expected));
                Assert.That(answer.EarlyEnd?.LeftOutToolCalls, Is.True);
                Assert.That(answer.Text, Is.EqualTo(TEXT));
            }
        }
    }

    [TestCase("stop")]
    [TestCase("tool_calls")]
    [TestCase("function_call")]
    [TestCase("eos_token")]
    [TestCase("")]
    [TestCase(null)]
    public async Task AnyOtherReasonLeavesTheAnswerAndItsToolsAlone(string? finishReason)
    {
        // Google ends an answer with "stop" although it asks for tools, and other servers name no reason or one of their own:
        var requests = new List<string>();
        var withCall = await ScriptedAnswer.WithToolsAsync(Adapter(requests, Answer(finishReason, COMPLETE_CALL), Answer("stop", TEXT_LINES)));

        using (Assert.EnterMultipleScope())
        {
            Assert.That(requests, Has.Count.EqualTo(2));
            Assert.That(requests[^1], Does.Contain("call_1"));
            Assert.That(withCall.Text, Is.EqualTo(TEXT));
            Assert.That(withCall.EarlyEnd, Is.Null);
        }

        foreach (var answer in await WithAndWithoutTools(Answer(finishReason, TEXT_LINES)))
        {
            using (Assert.EnterMultipleScope())
            {
                Assert.That(answer.Text, Is.EqualTo(TEXT));
                Assert.That(answer.EarlyEnd, Is.Null);
            }
        }
    }

    [Test]
    public async Task AnAnswerWhichNeverGotToItsFirstWordSaysWhy([Values("{}", "null")] string delta)
    {
        // A content filter may stop an answer before its first word, and some servers then send no delta at all:
        string[] stream = [$$$"""{"choices":[{"index":0,"delta":{{{delta}}},"finish_reason":"content_filter"}]}""", DONE];
        var answer = await ScriptedAnswer.WithToolsAsync(Adapter([], stream));

        using (Assert.EnterMultipleScope())
        {
            Assert.That(answer.Text, Is.Empty);
            Assert.That(answer.EarlyEnd?.Reason, Is.EqualTo(EarlyAnswerEndReason.CONTENT_FILTER));
            Assert.That(answer.EndedWithoutAnswer, Is.True);
        }
    }

    [Test]
    public async Task ALaterReasonDoesNotTakeAnEarlyEndBack()
    {
        string[] stream = [..TEXT_LINES, End("length"), End("stop"), USAGE, DONE];
        foreach (var answer in await WithAndWithoutTools(stream))
            Assert.That(answer.EarlyEnd?.Reason, Is.EqualTo(EarlyAnswerEndReason.OUTPUT_LIMIT));
    }

    [Test]
    public async Task TheReasonMayComeWithTheLastPieceOfTheText()
    {
        string[] stream = [TEXT_LINES[0], """{"choices":[{"index":0,"delta":{"content":"that up."},"finish_reason":"length"}],"usage":{"prompt_tokens":1200,"completion_tokens":20}}""", DONE];
        foreach (var answer in await WithAndWithoutTools(stream))
        {
            using (Assert.EnterMultipleScope())
            {
                Assert.That(answer.Text, Is.EqualTo(TEXT));
                Assert.That(answer.EarlyEnd?.Reason, Is.EqualTo(EarlyAnswerEndReason.OUTPUT_LIMIT));
            }
        }
    }

    [Test]
    public async Task TheReasonMayComeWithTheSources()
    {
        const string SOURCES = """{"choices":[{"index":0,"delta":{"annotations":[{"type":"url_citation","url_citation":{"start_index":0,"end_index":4,"title":"Weather","url":"https://example.org/weather"}}]},"finish_reason":"length"}]}""";
        var answer = await ScriptedAnswer.WithoutToolsAsync<ChatCompletionDeltaStreamLine, ChatCompletionAnnotationStreamLine>([..TEXT_LINES, SOURCES, DONE]);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(answer.Sources, Has.Count.EqualTo(1));
            Assert.That(answer.EarlyEnd?.Reason, Is.EqualTo(EarlyAnswerEndReason.OUTPUT_LIMIT));
        }
    }

    [Test]
    public async Task TheTypesOfFireworksAndPerplexityKnowTheReasonAsWell()
    {
        string[] fireworks = Answer("length", TEXT_LINES);
        string[] perplexity = [..fireworks.Select(line => line.Replace("""{"choices":""", """{"search_results":[],"choices":""", StringComparison.Ordinal))];

        foreach (var answer in new[]
        {
            await ScriptedAnswer.WithoutToolsAsync<FireworksStreamLine, NoChatCompletionAnnotationStreamLine>(fireworks),
            await ScriptedAnswer.WithoutToolsAsync<PerplexityStreamLine, NoChatCompletionAnnotationStreamLine>(perplexity),
        })
        {
            using (Assert.EnterMultipleScope())
            {
                Assert.That(answer.Text, Is.EqualTo(TEXT));
                Assert.That(answer.EarlyEnd?.Reason, Is.EqualTo(EarlyAnswerEndReason.OUTPUT_LIMIT));
            }
        }
    }

    /// <summary>
    /// Reads the same stream once as a round with tools and once as a request without tools.
    /// </summary>
    private static async Task<IReadOnlyList<ContentText>> WithAndWithoutTools(string[] stream) =>
    [
        await ScriptedAnswer.WithToolsAsync(Adapter([], stream)),
        await ScriptedAnswer.WithoutToolsAsync<ChatCompletionDeltaStreamLine, ChatCompletionAnnotationStreamLine>(stream),
    ];

    private static string[] Answer(string? finishReason, params string[][] parts) => [..parts.SelectMany(part => part), End(finishReason), USAGE, DONE];

    private static string End(string? finishReason) => $$$"""{"choices":[{"index":0,"delta":{},"finish_reason":{{{(finishReason is null ? "null" : $"\"{finishReason}\"")}}}}]}""";

    /// <summary>
    /// Builds an adapter whose requests are answered by the given streams, one after another.
    /// </summary>
    /// <param name="requests">Gets the JSON of every request.</param>
    /// <param name="rounds">The payloads of each round.</param>
    private static ChatCompletionToolCallingAdapter<ChatCompletionAPIRequest> Adapter(List<string> requests, params string[][] rounds) => new(
        (_, _, tools) => Task.FromResult(new ChatCompletionAPIRequest("model-a", [], true) { Tools = tools }),
        new TextMessage("You are a helpful assistant.", "system"),
        new Dictionary<string, object>(),
        ToolOffer.EMPTY,
        false,
        true,
        (request, streamEnd, token) =>
        {
            requests.Add(JsonSerializer.Serialize(request, ProviderJsonOptions.OPTIONS));
            return ScriptedStream.Lines(rounds[requests.Count - 1], streamEnd, token);
        },
        _ => [],
        NullLogger.Instance);
}