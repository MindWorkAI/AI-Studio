using System.Net;
using System.Text.Json;

using AIStudio.Models;
using AIStudio.Provider;
using AIStudio.Provider.Anthropic;
using AIStudio.Provider.OpenAI;
using AIStudio.Tests.Serialization;
using AIStudio.Tests.Tools.Web;
using AIStudio.Tools.ToolCallingSystem;

using Microsoft.Extensions.Logging.Abstractions;

namespace AIStudio.Tests.Provider.ToolCalling;

/// <summary>
/// Checks what happens when Anthropic cannot compile the strict tools of a request, because together they are too large.
/// </summary>
/// <remarks>
/// Anthropic states no number for this limit, so tools within the budget of AnthropicStrictToolBudget may still exceed
/// it. Claude Haiku 5.5 refused a request with 13 strict tools this way, on 2026-12-27.
/// </remarks>
[TestFixture]
public sealed class AnthropicStrictToolRefusalTests
{
    private const string MODEL_ID = "claude-test";
    private const string STRICT = "\"strict\":true";
    private const string NOT_STRICT = "\"strict\":false";
    private const string USER_MESSAGE = "The provider message is: 'Too large.'";
    private const string REFUSAL = """{"type":"error","error":{"type":"invalid_request_error","message":"The compiled grammar is too large, which would cause performance issues. Simplify your tool schemas or reduce the number of strict tools."},"request_id":"req_test"}""";

    /// <summary>
    /// The answer to every request which is not refused.
    /// </summary>
    private static readonly string[] ANSWER =
    [
        """{"type":"message_start","message":{"id":"msg_1","type":"message","role":"assistant","content":[],"usage":{"input_tokens":1200,"output_tokens":1}}}""",
        """{"type":"content_block_start","index":0,"content_block":{"type":"text","text":""}}""",
        """{"type":"content_block_delta","index":0,"delta":{"type":"text_delta","text":"It is sunny."}}""",
        """{"type":"content_block_stop","index":0}""",
        """{"type":"message_delta","delta":{"stop_reason":"end_turn","stop_sequence":null},"usage":{"output_tokens":30}}""",
        """{"type":"message_stop"}""",
    ];

    [Test]
    public async Task ARefusedRequestGoesOutAgainWithoutStrictMode()
    {
        var requests = new List<string>();
        var isCompleted = await ScriptedStream.RoundCompletesAsync(Adapter(requests, new(), RefusesStrictTools));

        using (Assert.EnterMultipleScope())
        {
            Assert.That(isCompleted, Is.True, "The user gets the answer and never learns about the refusal.");
            Assert.That(requests, Has.Count.EqualTo(2));
            Assert.That(requests[0], Does.Contain(STRICT));
            Assert.That(requests[1], Is.EqualTo(requests[0].Replace(STRICT, NOT_STRICT)), "Nothing but strict mode changes.");
        }
    }

    [Test]
    public async Task ARefusedRequestCountsAsAFailedAttempt()
    {
        var clock = new ManualClock();
        var tracker = new ModelRequestTracker(clock);
        var adapter = Adapter([], new(), request =>
        {
            clock.Advance(TimeSpan.FromSeconds(3));
            return IsStrict(request);
        });

        adapter.ReportTo(tracker);
        tracker.Start();
        await ScriptedStream.RoundCompletesAsync(adapter);
        var times = tracker.Stop();

        using (Assert.EnterMultipleScope())
        {
            Assert.That(tracker.FailedAttempts, Is.EqualTo(new ModelRequestFailedAttempt[] { new(HttpStatusCode.BadRequest, TimeSpan.FromSeconds(3), TimeSpan.Zero) }));
            Assert.That(tracker.Failure, Is.Null);
            Assert.That(times.Total, Is.EqualTo(TimeSpan.FromSeconds(6)));
            Assert.That(times.Prefill, Is.EqualTo(TimeSpan.FromSeconds(3)));
        }
    }

    [Test]
    public async Task TheRestOfTheAnswerStaysWithoutStrictMode()
    {
        var requests = new List<string>();
        var adapter = Adapter(requests, new(), RefusesStrictTools);

        await ScriptedStream.RoundCompletesAsync(adapter);
        await ScriptedStream.RoundCompletesAsync(adapter);

        Assert.That(requests.Select(IsStrict), Is.EqualTo(new[] { true, false, false }));
    }

    [Test]
    public async Task TheNextAnswerAvoidsTheRefusal()
    {
        var refusals = new AnthropicStrictToolRefusals();
        await ScriptedStream.RoundCompletesAsync(Adapter([], refusals, RefusesStrictTools));

        var requests = new List<string>();
        await ScriptedStream.RoundCompletesAsync(Adapter(requests, refusals, RefusesStrictTools));

        Assert.That(requests.Select(IsStrict), Is.EqualTo(new[] { false }), "The same tools would be refused again, after the whole chat was sent.");
    }

    [Test]
    public async Task AnotherModelKeepsStrictMode()
    {
        var refusals = new AnthropicStrictToolRefusals();
        await ScriptedStream.RoundCompletesAsync(Adapter([], refusals, RefusesStrictTools));

        var requests = new List<string>();
        await ScriptedStream.RoundCompletesAsync(Adapter(requests, refusals, _ => false, "claude-other"));

        Assert.That(requests.Select(IsStrict), Is.EqualTo(new[] { true }));
    }

    [Test]
    public void OnlyTheSameStrictToolsCountAsRefused()
    {
        var refusals = new AnthropicStrictToolRefusals();
        refusals.Add(MODEL_ID, [Tool("a", true), Tool("b", true), Tool("c", false)]);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(refusals.Contains(MODEL_ID, [Tool("a", true), Tool("b", true)]), Is.True, "A tool without strict mode adds nothing to the grammar.");
            Assert.That(refusals.Contains(MODEL_ID, [Tool("a", true), Tool("b", false)]), Is.False, "Fewer strict tools may fit.");
            Assert.That(refusals.Contains(MODEL_ID, [Tool("a", false), Tool("b", false)]), Is.False);
        }
    }

    [Test]
    public async Task ARefusalWithoutStrictToolsReachesTheUser()
    {
        //
        // The additional API parameters may ask for an answer in a schema, which may be too large as well.
        // Nothing is left to try then:
        //
        var requests = new List<string>();
        var adapter = Adapter(requests, new(), _ => true);

        var exception = await Assert.ThrowsAsync<ProviderRequestException>(async () => await ScriptedStream.RoundCompletesAsync(adapter));

        using (Assert.EnterMultipleScope())
        {
            Assert.That(exception?.UserMessage, Is.EqualTo(USER_MESSAGE));
            Assert.That(requests.Select(IsStrict), Is.EqualTo(new[] { true, false }));
        }
    }

    [TestCase(REFUSAL, true)]
    [TestCase("""{"type":"error","error":{"type":"invalid_request_error","message":"Schema is too complex for compilation."}}""", true)]
    [TestCase("""{"type":"error","error":{"type":"invalid_request_error","message":"tools.0.custom: For 'object' type, 'additionalProperties' must be explicitly set to false"}}""", false)]
    [TestCase("""{"type":"error","error":{"type":"invalid_request_error","message":"prompt is too long: 210000 tokens > 200000 maximum"}}""", false)]
    [TestCase("", false)]
    public void OnlySchemasWhichAreTooLargeCountAsSuch(string responseBody, bool areTooLarge)
    {
        Assert.That(ProviderAnthropic.AreSchemasTooLarge(responseBody), Is.EqualTo(areTooLarge));
    }

    private static bool IsStrict(string request) => request.Contains(STRICT);

    private static bool RefusesStrictTools(string request) => IsStrict(request);

    /// <summary>
    /// Builds an adapter with a single strict tool, whose requests are either refused or answered.
    /// </summary>
    /// <param name="requests">Gets the JSON of every request.</param>
    /// <param name="refusals">What the model refused before.</param>
    /// <param name="isRefused">Whether Anthropic refuses a request, given its JSON.</param>
    /// <param name="modelId">The ID of the model.</param>
    private static AnthropicToolCallingAdapter Adapter(List<string> requests, AnthropicStrictToolRefusals refusals, Func<string, bool> isRefused, string modelId = MODEL_ID) => new(
        new Model(modelId, null),
        ModelProfile.UNKNOWN,
        [new TextMessage("How is the weather?", "user")],
        "You are a helpful assistant.",
        1024,
        new Dictionary<string, object>(),
        ToolOffer.Direct([new(JsonSampleRequests.Tool(), null!)]),
        (request, streamEnd, token) =>
        {
            var json = JsonSerializer.Serialize(request, ProviderJsonOptions.OPTIONS);
            requests.Add(json);
            return isRefused(json) ? Refused() : ScriptedStream.Lines(ANSWER, streamEnd, token);
        },
        refusals,
        NullLogger.Instance);

    /// <summary>
    /// A stream which fails before its first line, as the shared stream reader ends a refused request.
    /// </summary>
    private static async IAsyncEnumerable<ServerSentEvent> Refused()
    {
        await Task.FromException(new ProviderRequestException(ProviderRequestFailureReason.TOOL_SCHEMAS_TOO_LARGE, USER_MESSAGE, HttpStatusCode.BadRequest, "Bad Request", REFUSAL));
        yield break;
    }

    private static AnthropicTool Tool(string name, bool isStrict) => new() { Name = name, Strict = isStrict };
}