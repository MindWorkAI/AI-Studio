using System.Runtime.CompilerServices;

using AIStudio.Models;
using AIStudio.Provider;
using AIStudio.Provider.Anthropic;
using AIStudio.Provider.OpenAI;
using AIStudio.Tests.Provider.ToolCalling;
using AIStudio.Tests.Tools.Web;
using AIStudio.Tools.ToolCallingSystem.Harness;

using Microsoft.Extensions.Logging.Abstractions;

namespace AIStudio.Tests.Tools.ToolCalling.Harness;

/// <summary>
/// Checks what the three wire formats contribute to the report about a request.
/// </summary>
/// <remarks>
/// A second passes before each line of an answer. The lines are shaped like those recorded on 2027-01-01, with made-up
/// values. Only the block of hidden thinking of Anthropic comes from its documentation.
/// </remarks>
[TestFixture]
[NonParallelizable]
public sealed class AdapterReportTests : ToolCallingLoopTestBase
{
    private static readonly string[] CHAT_COMPLETION =
    [
        """{"choices":[{"index":0,"delta":{"role":"assistant","content":""},"finish_reason":null}],"usage":{"prompt_tokens":186,"total_tokens":186,"completion_tokens":0,"completion_tokens_details":{"reasoning_tokens":0}}}""",
        """{"choices":[{"index":0,"delta":{"reasoning":"The"},"finish_reason":null}],"usage":{"prompt_tokens":186,"total_tokens":187,"completion_tokens":1,"completion_tokens_details":{"reasoning_tokens":1}}}""",
        """{"choices":[{"index":0,"delta":{"reasoning":" user"},"finish_reason":null}],"usage":{"prompt_tokens":186,"total_tokens":188,"completion_tokens":2,"completion_tokens_details":{"reasoning_tokens":2}}}""",
        """{"choices":[{"index":0,"delta":{"tool_calls":[{"id":"call-1","type":"function","index":0,"function":{"name":"test_tool"}}]},"finish_reason":null}],"usage":{"prompt_tokens":186,"total_tokens":190,"completion_tokens":4,"completion_tokens_details":{"reasoning_tokens":2}}}""",
        """{"choices":[{"index":0,"delta":{"tool_calls":[{"index":0,"function":{"arguments":"{}"}}]},"finish_reason":"tool_calls"}],"usage":{"prompt_tokens":186,"total_tokens":195,"completion_tokens":9,"completion_tokens_details":{"reasoning_tokens":2}}}""",
        "[DONE]",
    ];

    private static readonly string[] RESPONSES =
    [
        """{"type":"response.created","response":{"id":"resp_1","output":[]}}""",
        """{"type":"response.output_item.added","output_index":0,"item":{"type":"reasoning","id":"rs_1","summary":[]}}""",
        """{"type":"response.output_item.done","output_index":0,"item":{"type":"reasoning","id":"rs_1","summary":[]}}""",
        """{"type":"response.output_item.added","output_index":1,"item":{"type":"function_call","id":"fc_1","call_id":"call-1","name":"test_tool","arguments":"","status":"in_progress"}}""",
        """{"type":"response.function_call_arguments.delta","item_id":"fc_1","output_index":1,"delta":"{}"}""",
        """{"type":"response.completed","response":{"id":"resp_1","status":"completed","output":[{"type":"reasoning","id":"rs_1","summary":[]},{"type":"function_call","id":"fc_1","call_id":"call-1","name":"test_tool","arguments":"{}","status":"completed"}],"usage":{"input_tokens":186,"output_tokens":9,"output_tokens_details":{"reasoning_tokens":2},"total_tokens":195}}}""",
    ];

    private static readonly string[] MESSAGES =
    [
        """{"type":"message_start","message":{"id":"msg_1","type":"message","role":"assistant","content":[],"usage":{"input_tokens":186,"output_tokens":1}}}""",
        """{"type":"content_block_start","index":0,"content_block":{"type":"thinking","thinking":"","signature":""}}""",
        """{"type":"content_block_delta","index":0,"delta":{"type":"signature_delta","signature":"c3ludGhldGlj"}}""",
        """{"type":"content_block_stop","index":0}""",
        """{"type":"content_block_start","index":1,"content_block":{"type":"tool_use","id":"call-1","name":"test_tool","input":{}}}""",
        """{"type":"content_block_delta","index":1,"delta":{"type":"input_json_delta","partial_json":"{}"}}""",
        """{"type":"content_block_stop","index":1}""",
        """{"type":"message_delta","delta":{"stop_reason":"tool_use","stop_sequence":null},"usage":{"output_tokens":9,"output_tokens_details":{"thinking_tokens":2}}}""",
        """{"type":"message_stop"}""",
    ];

    private RecordingObserver observer = null!;
    private ManualClock clock = null!;

    private ToolCallingPolicy Policy => new() { Observer = this.observer, EndingToolIds = new HashSet<string>(StringComparer.Ordinal) { TOOL_ID } };

    [SetUp]
    public void StartAnew()
    {
        this.observer = new();
        this.clock = new();
    }

    [Test]
    public async Task ChatCompletionsReportThinkingCallsAndTokens()
    {
        var report = await this.ReportAsync(this.ChatCompletions(CHAT_COMPLETION));

        Assert.That(report, Is.EqualTo(Expected(Times(6, 2, 2, 2))));
    }

    [Test]
    public async Task TheResponsesApiReportsThinkingCallsAndTokens()
    {
        var report = await this.ReportAsync(this.Responses(RESPONSES));

        Assert.That(report, Is.EqualTo(Expected(Times(6, 2, 2, 2))), "The opened items say what the model does, since the API keeps the reasoning to itself.");
    }

    [Test]
    public async Task AnthropicReportsHiddenThinkingCallsAndTokens()
    {
        var report = await this.ReportAsync(this.Messages(MESSAGES));

        Assert.That(report, Is.EqualTo(Expected(Times(9, 2, 3, 4))), "The block says that the model thinks, although no word of it arrives.");
    }

    [Test]
    public async Task HiddenThinkingShowsNothingInTheChat()
    {
        var chunks = new List<ContentStreamChunk>();
        await this.RunIntoAsync(chunks, new(), this.Messages(MESSAGES), this.Policy, OfferOf(Tool()), clock: this.clock);

        Assert.That(chunks.Any(chunk => chunk.IsReasoning), Is.False, "The chat behaves as before; only the report knows more.");
    }

    [Test]
    public async Task AStreamWhichBreaksOffKeepsTheTokensSoFar()
    {
        var report = await this.ReportAsync(this.ChatCompletions([..CHAT_COMPLETION[..3], ScriptedStream.CUT_OFF]));

        using (Assert.EnterMultipleScope())
        {
            Assert.That(report.Outcome, Is.EqualTo(ToolCallingRequestOutcome.FAILED));
            Assert.That(report.PromptTokens, Is.EqualTo(186));
            Assert.That(report.OutputUsage, Is.EqualTo(new OutputTokenUsage(2, 2)), "They are paid for, whatever became of the answer.");
        }
    }

    [Test]
    public async Task TheTimesOfTheServerArriveInTheReport()
    {
        // Ollama states them next to the usage:
        string[] lines =
        [
            """{"choices":[{"index":0,"delta":{"role":"assistant","content":"It rains."},"finish_reason":"stop"}]}""",
            """{"choices":[],"usage":{"prompt_tokens":62,"completion_tokens":72,"total_tokens":134},"timings":{"prompt_n":62,"prompt_ms":1555.5}}""",
            "[DONE]",
        ];

        var report = await this.ReportAsync(this.ChatCompletions(lines));

        Assert.That(report.ServerTimings, Is.EqualTo(new ServerTimings(null, TimeSpan.FromMilliseconds(1555.5))));
    }

    private static ToolCallingRequestReport Expected(ModelRequestTimes times) => new(1, 1, false)
    {
        Outcome = ToolCallingRequestOutcome.REQUESTED_TOOLS,
        PromptTokens = 186,
        OutputUsage = new(9, 2),
        Times = times,
    };

    /// <summary>
    /// Runs one request and returns the report about it. The tool which the model calls ends the run.
    /// </summary>
    private async Task<ToolCallingRequestReport> ReportAsync(IToolCallingProviderAdapter adapter)
    {
        await this.RunIntoAsync([], new(), adapter, this.Policy, OfferOf(Tool()), clock: this.clock);
        return this.observer.Requests.Single();
    }

    private ChatCompletionToolCallingAdapter<ChatCompletionAPIRequest> ChatCompletions(string[] lines) => new(
        (_, _, tools) => Task.FromResult(new ChatCompletionAPIRequest("model-a", [], true) { Tools = tools }),
        new TextMessage("You are a helpful assistant.", "system"),
        new Dictionary<string, object>(),
        OfferOf(Tool()),
        false,
        true,
        (_, streamEnd, token) => this.Lines(lines, streamEnd, token),
        _ => [],
        NullLogger.Instance);

    private ResponsesToolCallingAdapter Responses(string[] lines) => new(new Model("gpt-5", null), ModelProfile.UNKNOWN, [], new Dictionary<string, object>(), OfferOf(Tool()), (_, streamEnd, token) => this.Lines(lines, streamEnd, token));

    private AnthropicToolCallingAdapter Messages(string[] lines) => new(new Model("claude-test", null), ModelProfile.UNKNOWN, [new TextMessage("How is the weather?", "user")], "You are a helpful assistant.", 1024, new Dictionary<string, object>(), OfferOf(Tool()), (_, streamEnd, token) => this.Lines(lines, streamEnd, token), new AnthropicStrictToolRefusals(), NullLogger.Instance);

    /// <summary>
    /// Hands out the lines, each of them a second after the one before.
    /// </summary>
    private async IAsyncEnumerable<ServerSentEvent> Lines(string[] lines, ServerSentEventStreamEnd streamEnd, [EnumeratorCancellation] CancellationToken token)
    {
        await foreach (var line in ScriptedStream.Lines(lines, streamEnd, token))
        {
            this.clock.Advance(TimeSpan.FromSeconds(1));
            yield return line;
        }
    }

    private static ModelRequestTimes Times(int total, int prefill, int thinking, int writing) => new(TimeSpan.FromSeconds(total), TimeSpan.FromSeconds(prefill), TimeSpan.FromSeconds(thinking), TimeSpan.FromSeconds(writing));
}