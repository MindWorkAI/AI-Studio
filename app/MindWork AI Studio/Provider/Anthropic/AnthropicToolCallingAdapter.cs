using System.Runtime.CompilerServices;

using AIStudio.Models;
using AIStudio.Provider.OpenAI;
using AIStudio.Tools.ToolCallingSystem;
using AIStudio.Tools.ToolCallingSystem.Harness;

namespace AIStudio.Provider.Anthropic;

/// <summary>
/// Speaks the Anthropic messages wire format for the tool calling loop.
/// </summary>
/// <remarks>
/// Anthropic works in content blocks rather than in separate message kinds: the model's turn is
/// one assistant message whose blocks may mix text, thinking, and tool uses, and the results go
/// back as tool result blocks inside a single user message. That difference is what made this
/// provider hard to support before the loop and the wire format were separated — it is now the
/// only thing this class is about.
/// </remarks>
public sealed class AnthropicToolCallingAdapter(Model chatModel, ModelProfile modelProfile, IList<IMessageBase> baseMessages, string systemPrompt, int maxTokens,
    IDictionary<string, object> apiParameters, ToolOffer offer,
    Func<ChatRequest, ServerSentEventStreamEnd, CancellationToken, IAsyncEnumerable<ServerSentEvent>> streamRequestAsync,
    AnthropicStrictToolRefusals strictToolRefusals, ILogger logger) : IToolCallingProviderAdapter
{
    /// <summary>
    /// The tools of the next request, each as strict as the model allows.
    /// </summary>
    /// <remarks>
    /// The newer models refuse a request once the list changed after they thought about it. For them, the list
    /// holds every tool of the answer from the start and stays as it is.
    /// </remarks>
    private IList<AnthropicTool> offeredTools = OfferTools(chatModel, modelProfile, offer.ToolsAtStart, modelProfile.ToolLoading is ToolLoading.DEFERRED_TOOLS ? offer.DeferredTools : [], strictToolRefusals, logger);

    private readonly List<IMessageBase> internalMessages = [];
    private readonly List<object> pendingToolResults = [];
    private readonly List<SubContentText> pendingTexts = [];
    private readonly List<string> recordedRequestTexts = [];
    private AnthropicResponse? lastResponse;
    private ModelRequestTracker? requestTracker;

    /// <inheritdoc />
    public IReadOnlyList<string> RecordedRequestTexts => this.recordedRequestTexts;

    /// <inheritdoc />
    public void ReportTo(ModelRequestTracker tracker) => this.requestTracker = tracker;

    /// <inheritdoc />
    public async IAsyncEnumerable<ToolCallingStreamEvent> ExecuteRoundAsync(string? finalResponseInstruction, bool mayCallTools, [EnumeratorCancellation] CancellationToken token = default)
    {
        // The answer of the previous round was recorded, if at all. From here on, there is none until this round has one:
        this.lastResponse = null;

        //
        // The results of the previous round are flushed here rather than when they were recorded:
        // they all belong in one user message, and only now is it certain that no more are coming.
        // A second attempt at a round finds them in place already and sends the same messages again.
        //
        if (this.pendingToolResults.Count > 0)
        {
            this.internalMessages.Add(new AnthropicToolResultMessage([..this.pendingToolResults, ..this.pendingTexts]));
            this.pendingToolResults.Clear();
            this.pendingTexts.Clear();
        }

        //
        // The final round only adds to the request of the round before. The thinking of the earlier rounds goes
        // back with it, and newer models refuse thinking whose system prompt, tools, or earlier messages have
        // changed since. So the tools stay, and the tool choice forbids their use, which is not checked. The
        // instruction stands behind the results of the tools; Anthropic joins both into one turn of the user.
        // It belongs to this request alone, so that a second attempt does not carry it twice.
        //
        List<IMessageBase> messages = [..baseMessages, ..this.internalMessages];
        if (finalResponseInstruction is not null)
            messages.Add(new TextMessage(finalResponseInstruction, "user"));

        var request = new ChatRequest
        {
            Model = chatModel.Id,
            Messages = messages,
            System = systemPrompt,
            MaxTokens = maxTokens,
            Stream = true,
            Tools = this.offeredTools.Count > 0 ? this.offeredTools : null,
            ToolChoice = !mayCallTools && this.offeredTools.Count > 0 ? AnthropicToolChoice.NONE : null,

            // A tool choice from the settings of the provider holds only while the model may call tools. From a copy,
            // because the parameters serve every round:
            AdditionalApiParameters = mayCallTools
                ? apiParameters
                : AdditionalApiParametersParser.RemoveKeys(new Dictionary<string, object>(apiParameters), ["tool_choice"]),
        };

        //
        // The text goes out while it is being written; the blocks are put back together behind
        // it, because they have to return to the provider exactly as they arrived. The usage goes
        // out with every round: which of them describes the conversation is the loop's decision,
        // which knows which round this is.
        //
        var streamEnd = new ServerSentEventStreamEnd();
        var accumulator = new AnthropicMessageStreamAccumulator();
        await foreach (var serverSentEvent in this.StreamRoundAsync(request, streamEnd, token))
        {
            var part = accumulator.Process(serverSentEvent);
            if (part.HasContent || part.Usage.IsKnown || part.IsReasoning)
                yield return ToolCallingStreamEvent.TextDelta(new ContentStreamChunk(part.TextDelta, [], Usage: part.Usage) { IsReasoning = part.IsReasoning });

            // With every line, since the stream may end at any of them:
            this.requestTracker?.Report(accumulator.OutputUsage);
            if (part.StartsThinking)
                this.requestTracker?.Think();

            if (part.StartsToolCall)
                this.requestTracker?.Write();
        }

        // A stream which was cut off ends the round without an outcome, cf. IToolCallingProviderAdapter.ExecuteRoundAsync:
        if (!streamEnd.IsReached)
            yield break;

        var response = accumulator.Build();
        if (response is null)
            yield break;

        //
        // Not even a call whose block was closed may run, and nothing of the answer may go back, so it
        // is not kept. The loop decides whether to ask again:
        //
        if (response.FailedSchemaEnforcement)
        {
            yield return ToolCallingStreamEvent.RoundDiscarded(response.StopReason);
            yield break;
        }

        this.lastResponse = response;
        var toolUses = response.GetToolUses();
        yield return ToolCallingStreamEvent.RoundCompleted(new ToolCallingRound(
            response.GetTextOutput(),
            toolUses
                .Select(toolUse => new ToolCallingRequestedCall(
                    toolUse.Id,
                    toolUse.Name,
                    toolUse.Arguments,
                    ToolExecutor.IsValidArgumentsJson(toolUse.Arguments)))
                .ToList(),
            [])
        {
            EarlyEnd = AnthropicStopReason.ToEarlyAnswerEnd(response.StopReason, response.StopDetails, toolUses.Count > 0),
        });
    }

    /// <inheritdoc />
    public void RecordAssistantTurn()
    {
        if (this.lastResponse is null)
            return;

        //
        // The blocks go back exactly as they arrived. Thinking blocks in particular have to be
        // returned unchanged for the model to continue from them.
        //
        this.internalMessages.Add(new AnthropicMessage([..this.lastResponse.Content]));

        //
        // And they are counted exactly as they arrived, for the same reason: a thinking block is
        // sent back whole, so what it costs is what it says, not what we could read out of it.
        //
        foreach (var contentBlock in this.lastResponse.Content)
            this.recordedRequestTexts.Add(contentBlock.GetRawText());
    }

    /// <inheritdoc />
    public void RecordToolResult(string callId, string content, bool isError = false)
    {
        this.pendingToolResults.Add(new AnthropicToolResultContent
        {
            ToolUseId = callId,
            Content = content,
            IsError = isError,
        });

        //
        // Noted here rather than when the results are flushed into their message: the round they
        // belong to is over, and whoever asks in the meantime has to see what it cost.
        //
        if (!string.IsNullOrWhiteSpace(content))
            this.recordedRequestTexts.Add(content);
    }

    /// <inheritdoc />
    /// <remarks>
    /// A model which knows deferred tools has the tools in its list already, so the result only refers
    /// to them. What it should read about them stands behind all results of the round, since a text
    /// between two results is refused.
    /// </remarks>
    public void RecordLoadedTools(string callId, string content, IReadOnlyList<RunnableTool> loadedTools)
    {
        if (modelProfile.ToolLoading is not ToolLoading.DEFERRED_TOOLS)
        {
            this.offeredTools = OfferTools(chatModel, modelProfile, offer.ToolsInContext, [], strictToolRefusals, logger);
            this.RecordToolResult(callId, content);
            return;
        }

        this.pendingToolResults.Add(new AnthropicToolReferenceResultContent
        {
            ToolUseId = callId,
            Content = [..loadedTools.Select(tool => new AnthropicToolReference { ToolName = tool.Definition.Function.Name })],
        });

        if (string.IsNullOrWhiteSpace(content))
            return;

        this.pendingTexts.Add(new SubContentText(SubContentType.TEXT, content));
        this.recordedRequestTexts.Add(content);
    }

    /// <summary>
    /// Sends the request of a round, and sends it again without strict mode when its strict tools are too large.
    /// </summary>
    /// <remarks>
    /// Anthropic states some numbers for strict tools, which AnthropicStrictToolBudget keeps, but also limits the size
    /// of the grammar it compiles from them, without a number. So tools within the budget may still be refused. The
    /// refusal comes before the model starts, so there is nothing to take back.<br/><br/>
    /// The tools keep the new state for the rest of the answer. That is no change the newer models would refuse: they
    /// check the tools against their earlier thinking, but they had their whole list from the first round on, so the
    /// first round is refused or none.
    /// </remarks>
    private async IAsyncEnumerable<ServerSentEvent> StreamRoundAsync(ChatRequest request, ServerSentEventStreamEnd streamEnd, [EnumeratorCancellation] CancellationToken token)
    {
        var isRefused = false;
        await using (var serverSentEvents = streamRequestAsync(request, streamEnd, token).GetAsyncEnumerator(token))
        {
            while (true)
            {
                try
                {
                    if (!await serverSentEvents.MoveNextAsync())
                        break;
                }
                catch (ProviderRequestException e) when (e.FailureReason is ProviderRequestFailureReason.TOOL_SCHEMAS_TOO_LARGE && this.offeredTools.Any(tool => tool.Strict))
                {
                    this.requestTracker?.FailAttempt(e.StatusCode);
                    isRefused = true;
                    break;
                }

                yield return serverSentEvents.Current;
            }
        }

        if (!isRefused)
            yield break;

        logger.LogWarning("The strict tools are too large together for the model '{ChatModelId}'. The request is sent again with all tools out of strict mode. These tools were strict: {ToolNames}.", chatModel.Id, string.Join(", ", this.offeredTools.Where(tool => tool.Strict).Select(tool => tool.Name)));
        strictToolRefusals.Add(chatModel.Id, this.offeredTools);
        this.offeredTools = AnthropicStrictToolBudget.WithoutStrictMode(this.offeredTools);
        this.requestTracker?.StartNextAttempt();
        await foreach (var serverSentEvent in streamRequestAsync(request with { Tools = this.offeredTools }, streamEnd, token))
            yield return serverSentEvent;
    }

    private static IList<AnthropicTool> OfferTools(Model chatModel, ModelProfile modelProfile, IReadOnlyList<RunnableTool> visibleTools, IReadOnlyList<RunnableTool> deferredTools, AnthropicStrictToolRefusals strictToolRefusals, ILogger logger)
    {
        List<AnthropicTool> tools =
        [
            ..visibleTools.Select(tool => ProviderToolAdapters.ToAnthropicTool(tool.Definition)),
            ..deferredTools.Select(tool => ProviderToolAdapters.ToAnthropicTool(tool.Definition) with { DeferLoading = true }),
        ];

        var offeredTools = AnthropicStrictToolBudget.Apply(tools, modelProfile.StrictTools);
        var toolsBeyondLimits = tools.Zip(offeredTools).Where(x => x.First.Strict && !x.Second.Strict).Select(x => x.Second.Name).ToList();
        if (toolsBeyondLimits.Count > 0)
            logger.LogInformation("The selected tools exceed what the model '{ChatModelId}' allows in strict mode. These tools go out without it: {ToolNames}.", chatModel.Id, string.Join(", ", toolsBeyondLimits));

        if (!strictToolRefusals.Contains(chatModel.Id, offeredTools))
            return offeredTools;

        logger.LogInformation("The model '{ChatModelId}' refused these strict tools before, because they are too large together. All tools go out without strict mode.", chatModel.Id);
        return AnthropicStrictToolBudget.WithoutStrictMode(offeredTools);
    }
}