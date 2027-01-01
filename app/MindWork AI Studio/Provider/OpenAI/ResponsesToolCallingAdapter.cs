using System.Runtime.CompilerServices;

using AIStudio.Models;
using AIStudio.Tools.ToolCallingSystem;
using AIStudio.Tools.ToolCallingSystem.Harness;

namespace AIStudio.Provider.OpenAI;

/// <summary>
/// Speaks the OpenAI Responses wire format for the tool calling loop.
/// </summary>
/// <remarks>
/// Function calls arrive as output items and results go back as function call output items,
/// correlated by call ID. Unlike Chat Completions, the whole output of a round has to be sent
/// back for the next one, reasoning items included, or the API refuses to continue.
/// </remarks>
public sealed class ResponsesToolCallingAdapter(Model chatModel, ModelProfile modelProfile, IList<object> baseInput, IDictionary<string, object> apiParameters,
    ToolOffer offer,
    Func<ResponsesAPIRequest, ServerSentEventStreamEnd, CancellationToken, IAsyncEnumerable<ServerSentEvent>> streamRequestAsync) : IToolCallingProviderAdapter
{
    private readonly List<object> internalItems = [];
    private readonly List<object> pendingTools = [];
    private readonly List<string> recordedRequestTexts = [];
    private ResponsesResponse? lastResponse;
    private ModelRequestTracker? requestTracker;

    /// <inheritdoc />
    public IReadOnlyList<string> RecordedRequestTexts => this.recordedRequestTexts;

    /// <inheritdoc />
    public void ReportTo(ModelRequestTracker tracker) => this.requestTracker = tracker;

    /// <summary>
    /// The tools offered to the model: our local functions.
    /// </summary>
    /// <remarks>
    /// The newer models forget what they thought once the list changed. For them, a further tool arrives with an
    /// item of the conversation, and the list stays as it is.
    /// </remarks>
    private IList<object> offeredTools = ToResponsesTools(offer.ToolsAtStart);

    /// <inheritdoc />
    public async IAsyncEnumerable<ToolCallingStreamEvent> ExecuteRoundAsync(string? finalResponseInstruction, bool mayCallTools, [EnumeratorCancellation] CancellationToken token = default)
    {
        //
        // The tools loaded in the previous round come in behind all its results, where they keep their place. A second
        // attempt at a round finds them there already and sends the same items again.
        //
        if (this.pendingTools.Count > 0)
        {
            this.internalItems.Add(new ResponsesAdditionalToolsItem { Tools = [..this.pendingTools] });
            this.pendingTools.Clear();
        }

        //
        // The final round only adds to the request of the round before. Newer models drop the reasoning items of the
        // earlier rounds, without any error, once the tools or an earlier message changed. So the tools stay, and the
        // tool choice forbids their use. The instruction stands at the end, in the role of the system prompt. It
        // belongs to this request alone, so that a second attempt does not carry it twice.
        //
        List<object> requestInput = [..baseInput, ..this.internalItems];
        if (finalResponseInstruction is not null)
            requestInput.Add(new TextMessage(finalResponseInstruction, baseInput.FirstOrDefault() is TextMessage systemPrompt ? systemPrompt.Role : "developer"));

        var request = new ResponsesAPIRequest
        {
            Model = chatModel.Id,
            Input = requestInput,
            Stream = true,
            Store = false,
            Tools = this.offeredTools,
            ToolChoice = !mayCallTools && this.offeredTools.Count > 0 ? "none" : null,

            // A tool choice from the settings of the provider holds only while the model may call tools. From a copy,
            // because the parameters serve every round:
            AdditionalApiParameters = mayCallTools
                ? apiParameters
                : AdditionalApiParametersParser.RemoveKeys(new Dictionary<string, object>(apiParameters), ["tool_choice"]),
        };

        //
        // The text goes out while it is being written, the round only once the stream closed it.
        // Sources travel with the text because the API announces them as it cites them. The usage
        // goes out with every round: which of them describes the conversation is the loop's
        // decision, which knows which round this is.
        //
        var streamEnd = new ServerSentEventStreamEnd();
        var accumulator = new ResponsesStreamAccumulator();
        await foreach (var serverSentEvent in streamRequestAsync(request, streamEnd, token))
        {
            var part = accumulator.Process(serverSentEvent);
            if (part.HasContent || part.Usage.IsKnown || part.IsReasoning)
                yield return ToolCallingStreamEvent.TextDelta(new ContentStreamChunk(part.TextDelta, part.Sources, Usage: part.Usage) { IsReasoning = part.IsReasoning });

            // With every line, since the stream may end at any of them:
            this.requestTracker?.Report(accumulator.OutputUsage);
            if (part.StartsToolCall)
                this.requestTracker?.Write();
        }

        // A stream which was cut off ends the round without an outcome, cf. IToolCallingProviderAdapter.ExecuteRoundAsync:
        if (!streamEnd.IsReached)
            yield break;

        var response = accumulator.Build();
        if (response is null)
            yield break;

        this.lastResponse = response;
        yield return ToolCallingStreamEvent.RoundCompleted(new ToolCallingRound(
            response.GetTextOutput(),
            response.GetFunctionCalls()
                .Select(call => new ToolCallingRequestedCall(
                    call.CallId ?? string.Empty,
                    call.Name ?? string.Empty,
                    call.Arguments ?? string.Empty,
                    !string.IsNullOrWhiteSpace(call.Name) && ToolExecutor.IsValidArgumentsJson(call.Arguments)))
                .ToList(),
            
            response.GetSources())
        {
            EarlyEnd = accumulator.EarlyEnd,
        });
    }

    /// <inheritdoc />
    public void RecordAssistantTurn()
    {
        if (this.lastResponse is null)
            return;

        // Every output item, not just the function calls: the API rejects a continuation whose
        // reasoning items are missing.
        foreach (var outputItem in this.lastResponse.Output)
        {
            this.internalItems.Add(outputItem);

            //
            // The item as it came in, because that is how it goes back out. Reading the text out
            // of it would mean knowing every item type the API has, including the ones it gains
            // later -- and a reasoning item nobody recognized would then cost nothing here while
            // costing its tokens on the wire.
            //
            this.recordedRequestTexts.Add(outputItem.GetRawText());
        }
    }

    /// <inheritdoc />
    /// <remarks>
    /// The Responses API has no error flag on a function call output, so a failure travels in the
    /// output like any other result.
    /// </remarks>
    public void RecordToolResult(string callId, string content, bool isError = false)
    {
        this.internalItems.Add(new ResponsesFunctionCallOutputItem
        {
            CallId = callId,
            Output = content,
        });

        if (!string.IsNullOrWhiteSpace(content))
            this.recordedRequestTexts.Add(content);
    }

    /// <inheritdoc />
    public void RecordLoadedTools(string callId, string content, IReadOnlyList<RunnableTool> loadedTools)
    {
        this.RecordToolResult(callId, content);

        var tools = ToResponsesTools(loadedTools);
        if (modelProfile.ToolLoading is ToolLoading.INPUT_ITEM)
            this.pendingTools.AddRange(tools);
        else
            this.offeredTools = [..this.offeredTools, ..tools];
    }

    private static List<object> ToResponsesTools(IReadOnlyList<RunnableTool> tools) => tools.Select(tool => (object)ProviderToolAdapters.ToResponsesTool(tool.Definition)).ToList();
}