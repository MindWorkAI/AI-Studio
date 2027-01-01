using AIStudio.Chat;
using AIStudio.Provider;
using AIStudio.Settings.DataModel;
using AIStudio.Tools.ToolCallingSystem;
using AIStudio.Tools.ToolCallingSystem.Harness;

using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace AIStudio.Tests.Tools.ToolCalling.Harness;

/// <summary>
/// What every test of the rules of a caller needs: a model which follows a script, tools which really run, and the loop between them.
/// </summary>
public abstract class ToolCallingLoopTestBase : ToolRegistryTestBase
{
    protected const string ANSWER = "Here is the answer.";
    protected const string RESULT = "It rains.";

    private static readonly ToolApprovalPolicy WITHOUT_QUESTIONS = ToolApprovalPolicy.DEFAULT with { Mode = ToolApprovalMode.NEVER_ASK };

    /// <summary>
    /// Runs the loop until it ends.
    /// </summary>
    /// <param name="model">The model.</param>
    /// <param name="policy">The rules of the caller, or null for the chat.</param>
    /// <param name="offer">The tools the model may call.</param>
    /// <param name="chatThread">The chat; when left out, a new one.</param>
    /// <param name="log">What the loop writes to; when left out, nowhere.</param>
    /// <param name="approval">Which calls need a confirmation; when left out, none.</param>
    /// <param name="clock">What measures the requests and the tools; when left out, the clock of the system.</param>
    /// <param name="token">The cancellation token of the request.</param>
    private protected async Task<LoopRun> RunAsync(ScriptedModel model, ToolCallingPolicy? policy, ToolOffer offer, ChatThread? chatThread = null, ILogger<ToolCallingLoop>? log = null, ToolApprovalPolicy? approval = null, TimeProvider? clock = null, CancellationToken token = default)
    {
        var chunks = new List<ContentStreamChunk>();
        var answer = new ContentText();
        await this.RunIntoAsync(chunks, answer, model, policy, offer, chatThread, log, approval, clock, token);
        return new(model, answer, chunks);
    }

    /// <summary>
    /// Runs the loop and keeps what it passed on, also when it ends with an exception.
    /// </summary>
    private protected async Task RunIntoAsync(List<ContentStreamChunk> chunks, ContentText answer, IToolCallingProviderAdapter model, ToolCallingPolicy? policy, ToolOffer offer, ChatThread? chatThread = null, ILogger<ToolCallingLoop>? log = null, ToolApprovalPolicy? approval = null, TimeProvider? clock = null, CancellationToken token = default)
    {
        var thread = chatThread ?? new ChatThread();
        thread.RuntimeToolCallingPolicy = policy;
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
            ToolApproval = approval ?? WITHOUT_QUESTIONS,
            RequestTracker = new(clock ?? TimeProvider.System),
        };

        await foreach (var chunk in new ToolCallingLoop(log ?? NullLogger<ToolCallingLoop>.Instance).RunAsync(model, context, token))
            chunks.Add(chunk);
    }

    /// <summary>
    /// A tool which answers with a text.
    /// </summary>
    /// <param name="toolId">The ID and the name of the tool.</param>
    /// <param name="result">What it returns.</param>
    private protected static TestTool Tool(string toolId = TOOL_ID, string result = RESULT) => new(Definition(toolId), execute: _ => new ToolExecutionResult { TextContent = result });

    /// <summary>
    /// A model which makes the same calls in every round, until it may call tools no longer. Then it answers.
    /// </summary>
    /// <param name="callsPerRound">How many calls it makes at once.</param>
    /// <param name="toolName">The tool it calls.</param>
    private protected static ScriptedModel CallingForever(int callsPerRound = 1, string toolName = TOOL_ID) => new(request => request.MayCallTools
        ? [Completed(string.Empty, [..Enumerable.Range(1, callsPerRound).Select(number => Call($"call-{request.Number}-{number}", toolName))])]
        : [Text(ANSWER), Completed(ANSWER)]);

    private protected static ToolCallingStreamEvent Text(string text) => ToolCallingStreamEvent.TextDelta(text);

    private protected static ToolCallingStreamEvent Completed(string text, params ToolCallingRequestedCall[] calls) => ToolCallingStreamEvent.RoundCompleted(new ToolCallingRound(text, calls, []));

    private protected static ToolCallingStreamEvent Discarded() => ToolCallingStreamEvent.RoundDiscarded("synthetic_reason");

    private protected static ToolCallingRequestedCall Call(string callId = "call-1", string toolName = TOOL_ID, string argumentsJson = "{}") => new(callId, toolName, argumentsJson, true);
}