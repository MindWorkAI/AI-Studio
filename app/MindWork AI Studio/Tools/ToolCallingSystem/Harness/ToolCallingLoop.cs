using System.Runtime.CompilerServices;

using AIStudio.Chat;
using AIStudio.Chat.Charts;
using AIStudio.Provider;
using AIStudio.Tools.RAG;

namespace AIStudio.Tools.ToolCallingSystem.Harness;

/// <summary>
/// The sequential tool calling loop: ask the model, run what it asked for, ask again.
/// </summary>
/// <remarks>
/// One implementation for every provider API. Everything that differs between Chat Completions,
/// the Responses API, and Anthropic's messages lives in the adapter, so adding a provider means
/// writing an adapter, not another loop.<br/><br/>
/// Tool calls run one after another. A tool may of course work concurrently inside itself, as the
/// web search does when it loads several pages.
/// </remarks>
public sealed class ToolCallingLoop(ILogger<ToolCallingLoop> logger) : IToolCallingLoop
{
    /// <summary>
    /// What separates the text of one round from the text of the next one.
    /// </summary>
    /// <remarks>
    /// A model may write before it calls a tool and again after the result came back. Without a
    /// separator, the last word of one round and the first of the next would run into each other,
    /// since each round is a text of its own rather than a continuation.
    /// </remarks>
    private const string ROUND_TEXT_SEPARATOR = "\n\n";

    /// <summary>
    /// How often a round is requested at most when its provider calls the answer unusable.
    /// </summary>
    /// <remarks>
    /// The request itself is fine, so asking again may well succeed. When it does not, further attempts
    /// rarely help, and the user pays for each of them. The notice in place of the answer names this
    /// number, cf. ToolCallingMessages.NoUsableAnswer.
    /// </remarks>
    private const int MAX_ATTEMPTS_PER_ROUND = 2;

    /// <summary>
    /// What the model reads when a tool which would end the run did not run, see ToolCallingPolicy.EndingToolIds.
    /// </summary>
    private const string ENDING_TOOL_HELD_BACK = "The tool was not run, because another tool call of the same response failed.";

    /// <inheritdoc />
    public async IAsyncEnumerable<ContentStreamChunk> RunAsync(
        IToolCallingProviderAdapter adapter,
        ToolCallingLoopContext context,
        [EnumeratorCancellation] CancellationToken token = default)
    {
        //
        // The observer of the caller hears how the run ended however it did: through an answer, an exception, or a
        // reader who went away. No iterator may hand on a chunk from within a try with a catch, hence by hand:
        //
        var recorder = new ToolCallingRecorder(context, logger);
        try
        {
            await using var chunks = this.RunAsync(adapter, context, recorder, token).GetAsyncEnumerator(token);
            while (true)
            {
                try
                {
                    if (!await chunks.MoveNextAsync())
                        break;
                }
                catch (Exception exception)
                {
                    recorder.Fail(exception, token.IsCancellationRequested);
                    throw;
                }

                yield return chunks.Current;
            }
        }
        finally
        {
            await recorder.EndRunAsync();
        }
    }

    /// <summary>
    /// Runs the conversation, and tells the recorder what happens in it.
    /// </summary>
    private async IAsyncEnumerable<ContentStreamChunk> RunAsync(
        IToolCallingProviderAdapter adapter,
        ToolCallingLoopContext context,
        ToolCallingRecorder recorder,
        [EnumeratorCancellation] CancellationToken token)
    {
        adapter.ReportTo(context.RequestTracker);
        var policy = context.Policy;
        var toolCallCount = 0;
        var toolResultCharacterCount = 0L;
        var toolSources = new List<Source>();
        var toolPassages = new List<SourcePassage>();
        var hasStreamedTextBefore = false;
        var isFirstRound = true;
        var roundNumber = 0;
        var discardedAttempts = 0;
        var loadingCalls = new ToolLoadingCalls(context, logger);

        //
        // A chart the user already sees counts as an answer, should the model say nothing more. The IDs of the
        // charts are unique within their answer, also of one which is continued and keeps its earlier charts:
        //
        var hasShownChart = false;
        var chartIds = new HashSet<string>(context.CurrentAssistantContent?.Charts.Select(chart => chart.Id) ?? [], StringComparer.Ordinal);

        while (true)
        {
            //
            // Both limits end the conversation the same way: the model is told that it has no
            // tools left and is asked for its best answer from what it already has.
            //
            var finalResponseInstruction = ToolSelectionRules.GetToolCallsUnavailableInstruction(policy, toolCallCount, toolResultCharacterCount);

            // A second attempt is still the same round:
            if (discardedAttempts is 0)
                roundNumber++;

            //
            // The caller has the last word on every request, see ToolCallingPolicy.BeforeRequestAsync.
            // When it ends the run, or the user stops while it takes its time, the answer keeps what
            // was written so far, and with it what the tools contributed. Neither is an error, and
            // neither asks for a notice in place of an answer.
            //
            if (policy.BeforeRequestAsync is { } beforeRequestAsync)
            {
                var decision = await AskCallerAsync(beforeRequestAsync, new(roundNumber, discardedAttempts + 1, toolCallCount, toolResultCharacterCount, finalResponseInstruction is not null), token);
                if (decision.EndsRun || token.IsCancellationRequested)
                {
                    recorder.RunOutcome = token.IsCancellationRequested ? ToolCallingRunOutcome.STOPPED : ToolCallingRunOutcome.ENDED_BY_CALLER;
                    await context.ResetToolRuntimeStatusAsync();
                    if (toolSources.Count > 0 || toolPassages.Count > 0)
                        yield return WithWhatTheToolsContributed(string.Empty);

                    yield break;
                }

                finalResponseInstruction = decision.LastRoundInstruction ?? finalResponseInstruction;
            }

            var finalResponseRequired = finalResponseInstruction is not null;

            ToolCallingRound? round = null;
            string? discardReason = null;
            var roundStreamedText = false;

            // What it takes to undo the round, in case its provider calls the answer unusable once it is out:
            var earlierRoundsStreamedText = hasStreamedTextBefore;
            var roundCharacters = 0;

            //
            // Every round is a message of its own, which the model may open with thinking. Only the
            // answer goes on, so that neither the text nor the separator below shows any thinking:
            //
            var thinking = new InlineThinkingSeparator();

            //
            // Only the first round passes on what its request cost. Its prompt is the conversation up
            // to the question, which is exactly what the next question will be sent after. Every later
            // round carries the tool calls and their results on top, and none of that is sent again
            // once the answer stands -- a report of such a round would count a chat far larger than
            // the one the next request carries. What the answer adds, all rounds of text together, is
            // counted from its text afterwards, cf. ReportedHistory.
            //
            // Decided here rather than in the adapters, because every wire format reports its usage
            // per request, and which request this is only the loop knows for all of them alike.
            //
            // A second attempt at the first round sends the same request again, so what the first
            // attempt reported stands.
            //
            var passesOnUsage = isFirstRound;
            isFirstRound = false;

            //
            // The model's words go out while the round is still running. That includes what it
            // writes before a tool call -- "let me look that up" -- which used to be dropped on
            // the floor because only the round's outcome was ever shown.
            //
            recorder.BeginRequest(roundNumber, discardedAttempts + 1, finalResponseRequired);
            await foreach (var streamEvent in adapter.ExecuteRoundAsync(finalResponseInstruction, !finalResponseRequired, token))
            {
                if (streamEvent.Kind is ToolCallingStreamEventKind.ROUND_COMPLETED)
                {
                    round = streamEvent.Round;
                    continue;
                }

                if (streamEvent.Kind is ToolCallingStreamEventKind.ROUND_DISCARDED)
                {
                    discardReason = streamEvent.DiscardReason;
                    continue;
                }
                
                if (streamEvent.Delta is null)
                    continue;

                var delta = thinking.Separate(streamEvent.Delta);
                recorder.Observe(delta);
                if (!passesOnUsage && delta.Usage.IsKnown)
                {
                    // A delta which carried nothing but the usage has nothing left to hand over:
                    if (delta.Content.Length is 0 && delta.Sources.Count is 0)
                        continue;

                    delta = delta with { Usage = TokenUsage.UNKNOWN };
                }

                if (NeedsSeparatorBefore(delta, ref roundStreamedText, ref hasStreamedTextBefore))
                {
                    roundCharacters += ROUND_TEXT_SEPARATOR.Length;
                    yield return new ContentStreamChunk(ROUND_TEXT_SEPARATOR, []);
                }

                roundCharacters += delta.Content.Length;
                yield return delta;
            }

            recorder.EndStream();

            //
            // The provider says only at the end that the answer must not be used, when its text is out
            // already. That text goes away again: left in the answer, it would return to the model with
            // the next message. Nothing else of the round was used yet, so no tool ran and nothing was
            // recorded. After a stop, nobody waits for another attempt, and the round ends like any
            // other which was stopped, see below.
            //
            if (discardReason is not null && !token.IsCancellationRequested)
            {
                await recorder.ReportRequestAsync(ToolCallingRequestOutcome.DISCARDED);
                if (roundCharacters > 0)
                    yield return new ContentStreamChunk(string.Empty, []) { CharactersTakenBack = roundCharacters };

                hasStreamedTextBefore = earlierRoundsStreamedText;
                discardedAttempts++;
                if (discardedAttempts < MAX_ATTEMPTS_PER_ROUND)
                {
                    logger.LogWarning(
                        "The provider called the answer of a tool calling round unusable. It is discarded and requested once more. Reason={DiscardReason}, ProviderInstanceName={ProviderInstanceName}, ProviderType={ProviderType}, ModelId={ModelId}",
                        discardReason,
                        context.ProviderInstanceName,
                        context.ProviderType,
                        context.ModelId);

                    continue;
                }

                logger.LogError(
                    "The provider called the answer of a tool calling round unusable on each of {Attempts} attempts. The conversation ends without an answer. Reason={DiscardReason}, ProviderInstanceName={ProviderInstanceName}, ProviderType={ProviderType}, ModelId={ModelId}",
                    discardedAttempts,
                    discardReason,
                    context.ProviderInstanceName,
                    context.ProviderType,
                    context.ModelId);

                recorder.RunOutcome = ToolCallingRunOutcome.WITHOUT_ANSWER;
                await context.ResetToolRuntimeStatusAsync();
                if (hasStreamedTextBefore)
                    yield return new ContentStreamChunk(ROUND_TEXT_SEPARATOR, []);

                yield return WithoutAnswer(ToolCallingMessages.NoUsableAnswer);
                yield break;
            }

            // What the separator held back, because it might have become a marker, is answer after all:
            if (thinking.Complete() is { } heldBack)
            {
                if (NeedsSeparatorBefore(heldBack, ref roundStreamedText, ref hasStreamedTextBefore))
                {
                    roundCharacters += ROUND_TEXT_SEPARATOR.Length;
                    yield return new ContentStreamChunk(ROUND_TEXT_SEPARATOR, []);
                }

                roundCharacters += heldBack.Content.Length;
                yield return heldBack;
            }

            //
            // No outcome means the round failed: its request errored out, or a stop, a timeout, or
            // a broken connection cut off its stream. The user has been told about an error
            // already, and a stop is none. The answer keeps what was written so far, and with it
            // what the tools of the earlier rounds contributed.
            //
            // A stop may also come after the provider closed the stream, before the round is acted
            // on. It ends the answer the same way: a round without text and without calls is then
            // no invalid answer of the provider, and a call of this round must not run after the
            // user said stop.
            //
            if (round is null || token.IsCancellationRequested)
            {
                recorder.RunOutcome = token.IsCancellationRequested ? ToolCallingRunOutcome.STOPPED : ToolCallingRunOutcome.FAILED;
                await recorder.ReportRequestAsync(token.IsCancellationRequested ? ToolCallingRequestOutcome.STOPPED : ToolCallingRequestOutcome.FAILED);
                await context.ResetToolRuntimeStatusAsync();
                if (toolSources.Count > 0 || toolPassages.Count > 0)
                    yield return WithWhatTheToolsContributed(string.Empty);

                yield break;
            }

            // Every round gets its attempts anew:
            discardedAttempts = 0;
            
            // A round which only thought gave no answer, even though its text is not empty. A chart the user sees is one:
            var roundHasText = roundStreamedText || round.TextOutput.HasTextBeyondThinkTags;
            var roundAnswered = roundHasText || hasShownChart;
            var takesBackText = round.EarlyEnd is { TakesBackText: true };
            if (round.Sources.Count > 0 && !takesBackText)
            {
                toolSources.MergeSources(round.Sources);
                context.CurrentAssistantContent?.KeepWhatTheToolsContributed(WithWhatTheToolsContributed(string.Empty));
            }

            //
            // The provider ended the answer before the model was done with it, so no call of this round
            // runs: a call may be cut off although it reads like a complete one, and a model may decline
            // right after one. Another attempt would send the same request again and end the same way,
            // so the conversation ends here. The user reads why below the answer, which keeps its text,
            // see EarlyAnswerEnd. Only when the model declined, the text of this round goes away.
            //
            if (round.EarlyEnd is { } earlyEnd)
            {
                // Without the explanation of the provider, which may quote the conversation:
                logger.LogWarning(
                    "The provider ended the answer of a tool calling round early. The conversation ends, and no tool of this round runs. Reason={EarlyEndReason}, ProviderReason={ProviderReason}, LeftOutToolCalls={LeftOutToolCalls}, HasText={HasText}, ProviderInstanceName={ProviderInstanceName}, ProviderType={ProviderType}, ModelId={ModelId}",
                    earlyEnd.Reason,
                    earlyEnd.ProviderReason,
                    round.Calls.Count,
                    roundHasText,
                    context.ProviderInstanceName,
                    context.ProviderType,
                    context.ModelId);

                var shownEnd = earlyEnd with { LeftOutToolCalls = round.Calls.Count > 0 };
                recorder.RunOutcome = ToolCallingRunOutcome.ENDED_EARLY;
                await recorder.ReportRequestAsync(ToolCallingRequestOutcome.ENDED_EARLY, shownEnd);
                await context.ResetToolRuntimeStatusAsync();
                yield return WithWhatTheToolsContributed(string.Empty) with
                {
                    CharactersTakenBack = takesBackText ? roundCharacters : 0,
                    EndsWithoutAnswer = takesBackText || !roundAnswered,
                    EarlyEnd = shownEnd,
                };

                yield break;
            }

            var asksForTools = round.Calls.Count > 0 && !finalResponseRequired;
            await recorder.ReportRequestAsync(asksForTools ? ToolCallingRequestOutcome.REQUESTED_TOOLS : roundHasText ? ToolCallingRequestOutcome.ANSWERED : ToolCallingRequestOutcome.EMPTY);

            //
            // A call without an ID cannot be answered: the provider correlates the result by that
            // ID, and inventing one would have the next request rejected. Nothing can be salvaged
            // from this round, so the conversation ends here.
            //
            if (round.Calls.Any(call => string.IsNullOrWhiteSpace(call.CallId)))
            {
                toolCallCount++;
                var unanswerable = context.ToolExecutor.CreateInvalidToolCallResult(string.Empty, toolCallCount);
                await context.AddToolInvocationAsync(unanswerable.Trace);

                // The user reads the error, the model nothing anymore:
                await recorder.ReportToolCallAsync(unanswerable.Trace, resultCharacters: 0);
                recorder.RunOutcome = ToolCallingRunOutcome.WITHOUT_ANSWER;
                await context.ResetToolRuntimeStatusAsync();
                yield return WithWhatTheToolsContributed(unanswerable.Content);
                yield break;
            }

            if (finalResponseRequired)
            {
                recorder.RunOutcome = roundAnswered ? ToolCallingRunOutcome.ANSWERED : ToolCallingRunOutcome.WITHOUT_ANSWER;
                await context.ResetToolRuntimeStatusAsync();
                
                //
                // The answer itself is out already, so what is left to hand over are the sources
                // the tools contributed. An empty chunk is how sources travel on their own; the
                // streaming paths of the providers attach their annotations the same way.
                //
                yield return roundAnswered ? WithWhatTheToolsContributed(string.Empty) : WithoutAnswer(ToolCallingMessages.NoAnswerAfterLimit);
                yield break;
            }

            if (round.Calls.Count is 0)
            {
                recorder.RunOutcome = roundAnswered ? ToolCallingRunOutcome.ANSWERED : ToolCallingRunOutcome.WITHOUT_ANSWER;
                await context.ResetToolRuntimeStatusAsync();
                if (roundAnswered)
                {
                    yield return WithWhatTheToolsContributed(string.Empty);
                    yield break;
                }

                if (toolCallCount > 0 || loadingCalls.HasHandledCalls)
                {
                    yield return WithoutAnswer(ToolCallingMessages.NoAnswerAfterToolCall);
                    yield break;
                }

                //
                // Neither text nor a tool call on the very first round: there is nothing to show
                // and nothing to run. Staying silent would look like a hung request, so this is
                // reported as what it is — a provider that did not answer.
                //
                logger.LogError(
                    "The tool calling response contained neither text nor tool calls. ProviderInstanceName={ProviderInstanceName}, ProviderType={ProviderType}, ModelId={ModelId}",
                    context.ProviderInstanceName,
                    context.ProviderType,
                    context.ModelId);

                throw ToolCallingMessages.InvalidToolCallingResponse(context.ProviderInstanceName);
            }

            // A tool which ends the run comes last, so that it knows what became of the other calls, see ToolCallingPolicy.EndingToolIds:
            var calls = policy.EndingToolIds.Count is 0 ? round.Calls : round.Calls.OrderBy(EndsRun).ToList();
            var hasFailedCall = false;
            var isEndedByTool = false;
            try
            {
                loadingCalls.BeginRound();
                var validToolNames = round.Calls
                    .Where(call => call.IsValid && !loadingCalls.Covers(call))
                    .Select(call => GetDisplayName(context, call.ToolName))
                    .ToList();

                if (validToolNames.Count > 0)
                    await context.ShowToolRuntimeStatusAsync(validToolNames);

                // The model's turn has to be recorded before its results, or the provider sees
                // results for a turn it does not know about:
                adapter.RecordAssistantTurn();
                await context.PublishPendingToolConversationAsync(adapter);

                foreach (var call in calls)
                {
                    // Asked again for each call, since an earlier one may have restricted the chat, which keeps tools back:
                    var isLoadingCall = loadingCalls.Covers(call);
                    if (!call.IsValid && !isLoadingCall)
                    {
                        hasFailedCall = true;
                        toolCallCount++;
                        var invalid = context.ToolExecutor.CreateInvalidToolCallResult(call.CallId, toolCallCount);
                        toolResultCharacterCount += invalid.Content.Length;
                        await context.AddToolInvocationAsync(invalid.Trace);
                        adapter.RecordToolResult(call.CallId, invalid.Content, isError: true);
                        await recorder.ReportToolCallAsync(invalid.Trace, invalid.Content.Length);
                        await context.PublishPendingToolConversationAsync(adapter);
                        continue;
                    }

                    //
                    // The limits are checked again per call, because one round may ask for
                    // several tools and the earlier ones can exhaust the budget. A tool which ends
                    // the run needs none of it:
                    //
                    var endsRun = EndsRun(call);
                    var resultBeyondLimit = ToolSelectionRules.GetResultBeyondLimit(policy, toolCallCount, toolResultCharacterCount);
                    if (resultBeyondLimit is not null && !endsRun)
                    {
                        adapter.RecordToolResult(call.CallId, resultBeyondLimit);
                        await context.PublishPendingToolConversationAsync(adapter);
                        continue;
                    }

                    // Such a call does nothing for the user, so it counts only when the model does not stop searching:
                    if (isLoadingCall)
                    {
                        // A tool which was called too early did not do what the model wanted, unlike a search:
                        hasFailedCall |= !loadingCalls.IsSearch(call);
                        if (await loadingCalls.HandleAsync(adapter, call, token))
                            toolCallCount++;

                        await context.PublishPendingToolConversationAsync(adapter);
                        continue;
                    }

                    toolCallCount++;

                    //
                    // Some calls run only once the user confirmed them, see ToolApprovalRules. A
                    // declined call counts towards the limit as well, so a model which asks again
                    // and again cannot keep the user clicking forever, and so does a call the tool
                    // refused before anybody was asked, so a model cannot try forever. A tool which
                    // is not runnable here needs no confirmation, since the executor refuses it anyway:
                    //
                    var tool = context.Offer.Find(call.ToolName);

                    // Nobody has to confirm a call which does not run, see ToolCallingPolicy.EndingToolIds:
                    var isHeldBack = endsRun && hasFailedCall && resultBeyondLimit is null;
                    var approval = tool is null || isHeldBack
                        ? ToolCallApproval.NOT_NEEDED
                        : await context.ApproveToolCallAsync(tool.Definition, tool.Implementation, call.ArgumentsJson, token);

                    var withoutRun = tool is null
                        ? null
                        : approval switch
                        {
                            _ when isHeldBack => context.ToolExecutor.CreateRefusedResult(call.CallId, tool.Definition, tool.Implementation, call.ArgumentsJson, toolCallCount, new(ToolInvocationTraceStatus.BLOCKED, ENDING_TOOL_HELD_BACK)),
                            { Refusal: { } refusal } => context.ToolExecutor.CreateRefusedResult(call.CallId, tool.Definition, tool.Implementation, call.ArgumentsJson, toolCallCount, refusal),
                            { DeclinedMessage: { } declinedMessage } => context.ToolExecutor.CreateDeclinedResult(call.CallId, tool.Definition, tool.Implementation, call.ArgumentsJson, toolCallCount, declinedMessage, approval.Decision),
                            _ => null,
                        };

                    if (withoutRun is not null)
                    {
                        hasFailedCall = true;
                        toolResultCharacterCount += withoutRun.Content.Length;
                        await context.AddToolInvocationAsync(withoutRun.Trace);
                        adapter.RecordToolResult(call.CallId, withoutRun.Content, isError: true);
                        await recorder.ReportToolCallAsync(withoutRun.Trace, withoutRun.Content.Length);
                        await context.PublishPendingToolConversationAsync(adapter);
                        continue;
                    }

                    //
                    // The user may have changed the call before allowing it, e.g., chosen another folder
                    // to search. It runs as changed, and the model reads so before the result, since it
                    // would take the result for the answer to the arguments it sent:
                    //
                    var changedArgumentsJson = approval.ChangedArgumentsJson;

                    // The progress ends with the call, before the answer shows the call as finished:
                    ToolCallOutcome outcome;
                    var toolStartedAt = context.RequestTracker.Clock.GetTimestamp();
                    using (var progress = new ToolProgressReporter(context.CurrentAssistantContent, TimeProvider.System))
                    {
                        outcome = await context.ToolExecutor.ExecuteAsync(
                            call.CallId,
                            call.ToolName,
                            changedArgumentsJson ?? call.ArgumentsJson,
                            context.Offer,
                            context.Provider,
                            context.ChatThread,
                            toolCallCount,
                            context.ProviderSettings,
                            progress.Report,
                            context.CurrentAssistantContent,
                            approval.ConfirmedRequirement,
                            context.KnownFileContents,
                            approval.ConfirmedCall,
                            token);
                    }

                    // Without storing the result somewhere else, and nothing ran for a tool nobody offered:
                    TimeSpan? toolDuration = tool is null ? null : context.RequestTracker.Clock.GetElapsedTime(toolStartedAt);

                    // Before anything keeps the result, so that none of it stays behind in full, see ToolCallingPolicy.ResultOffloader:
                    if (policy.ResultOffloader is { } offloader && !endsRun && outcome.Trace.Status is ToolInvocationTraceStatus.SUCCESS)
                        outcome = await offloader.OffloadAsync(outcome, logger, token);

                    // The answer keeps saying that the user allowed what the tool sent:
                    outcome.Trace.Approval = approval.Decision;

                    var resultForModel = changedArgumentsJson is null ? outcome.Content : ToolApprovalRules.WithArgumentsChangedByUser(ToolExecutor.DescribeChangedArguments(changedArgumentsJson, tool?.Implementation), outcome.Content);
                    toolResultCharacterCount += outcome.ResultBudgetCharacters + resultForModel.Length - outcome.Content.Length;
                    context.KeepAttachmentsFromTools(outcome.Attachments);
                    context.KnownFileContents.Add(outcome.KnownFileContents);
                    context.ChatThread.RequireProviderConfidence(outcome.RequiredProviderConfidence);
                    context.ChatThread.RequireDataSecurity(outcome.RequiredDataSecurity);
                    context.ChatThread.RequireOutboundDataRestriction(outcome.RequiredOutboundDataRestriction);
                    context.ChatThread.RuntimeWebAddressesFromTools.UnionWith(outcome.ReturnedWebAddresses);
                    context.CurrentAssistantContent?.KeepWebAddressesFromTools(outcome.ReturnedWebAddresses);

                    // Before the trace, which may lead to the chat being stored; the next call of the answer may already compute with them:
                    context.CurrentAssistantContent?.KeepStoredResults(outcome.StoredResults);
                    toolSources.MergeSources(outcome.Sources);
                    toolPassages.MergePassages(outcome.Passages);
                    context.CurrentAssistantContent?.KeepWhatTheToolsContributed(WithWhatTheToolsContributed(string.Empty));
                    await context.AddToolInvocationAsync(outcome.Trace);

                    // A blocked call counts as a failure towards the model as much as an errored
                    // one does: in both cases it did not get the data it asked for.
                    adapter.RecordToolResult(call.CallId, resultForModel, outcome.Trace.Status is not ToolInvocationTraceStatus.SUCCESS);
                    await recorder.ReportToolCallAsync(outcome.Trace, resultForModel.Length, toolDuration, outcome.OffloadId);
                    await context.PublishPendingToolConversationAsync(adapter);

                    //
                    // The chart goes into the answer right where the model called for it: after the text it wrote
                    // so far, before the text of its next round. Its anchor and its table travel in the same chunk
                    // as the chart itself, so the text never names a chart the answer lacks. The model's own turn
                    // was recorded before, without them: it wrote neither.
                    //
                    if (outcome.Chart is not null)
                    {
                        var chart = new ChatChart
                        {
                            Id = NextChartId(chartIds),
                            ToolCallId = call.CallId,
                            Spec = outcome.Chart,
                        };

                        //
                        // The anchor has to stand on a line of its own, or the chat does not find it: after the
                        // text of this run, and also after the text of an answer which is continued, which this
                        // run did not write.
                        //
                        var markdown = ChatChartMarkdown.ToMarkdown(chart);
                        var followsText = hasStreamedTextBefore || !string.IsNullOrEmpty(context.CurrentAssistantContent?.Text);
                        yield return new ContentStreamChunk(followsText ? $"{ROUND_TEXT_SEPARATOR}{markdown}" : markdown, []) { Charts = [chart] };
                        hasStreamedTextBefore = true;
                        hasShownChart = true;
                    }

                    hasFailedCall |= outcome.Trace.Status is not ToolInvocationTraceStatus.SUCCESS;
                    if (endsRun && outcome.Trace.Status is ToolInvocationTraceStatus.SUCCESS)
                    {
                        isEndedByTool = true;
                        break;
                    }
                }

                // Only now does the model read the results, so only the calls of its next round can build on them:
                context.KnownFileContents.EndRound();
            }
            finally
            {
                await context.ResetToolRuntimeStatusAsync();
            }

            // The tool handed over what the run is about, so it needs no answer on top:
            if (isEndedByTool)
            {
                recorder.RunOutcome = ToolCallingRunOutcome.ENDED_BY_TOOL;
                yield return WithWhatTheToolsContributed(string.Empty);
                yield break;
            }
        }

        bool EndsRun(ToolCallingRequestedCall call) => context.Offer.Find(call.ToolName) is { } tool && policy.EndingToolIds.Contains(tool.Definition.Id);

        //
        // What the tools contributed goes out with the last chunk of the conversation: the sources,
        // and the passages the model received from them. One way out for every way the conversation
        // ends, so none of them hands over the sources and forgets the passages. The answer keeps it
        // as well, for a conversation whose last chunk never arrives, see ContentText.KeepWhatTheToolsContributed.
        //
        ContentStreamChunk WithWhatTheToolsContributed(string content) => new(content, [..toolSources]) { Passages = [..toolPassages] };

        //
        // A notice in place of the answer is marked as such, so that whoever stores the answer as a result can tell
        // the two apart without reading the text:
        //
        ContentStreamChunk WithoutAnswer(string notice) => WithWhatTheToolsContributed(notice) with { EndsWithoutAnswer = true };
    }

    /// <summary>
    /// Asks the caller what happens with the next request, see ToolCallingPolicy.BeforeRequestAsync.
    /// </summary>
    /// <returns>The decision of the caller, or STOP when the user stopped while it took its time.</returns>
    private static async Task<ToolCallingRequestDecision> AskCallerAsync(Func<ToolCallingRequestStart, CancellationToken, Task<ToolCallingRequestDecision>> beforeRequestAsync, ToolCallingRequestStart start, CancellationToken token)
    {
        try
        {
            return await beforeRequestAsync(start, token);
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested)
        {
            return ToolCallingRequestDecision.STOP;
        }
    }

    /// <summary>
    /// Gives the next free ID of a chart in the answer, c1, c2, and so on, and notes it as taken.
    /// </summary>
    private static string NextChartId(HashSet<string> takenIds)
    {
        var number = takenIds.Count + 1;
        while (takenIds.Contains($"c{number}"))
            number++;

        var id = $"c{number}";
        takenIds.Add(id);
        return id;
    }

    /// <summary>
    /// Tells whether the separator has to go out in front of a delta, and notes whether the delta brings text.
    /// </summary>
    /// <remarks>
    /// The separator goes out once the new round actually has something to say: otherwise it would trail a round
    /// which only called a tool, or which only thought.
    /// </remarks>
    /// <param name="delta">The delta, without thinking.</param>
    /// <param name="roundStreamedText">Whether the current round brought text already.</param>
    /// <param name="hasStreamedTextBefore">Whether any round brought text already.</param>
    /// <returns>True, when the delta starts the text of its round after an earlier round which brought text.</returns>
    private static bool NeedsSeparatorBefore(ContentStreamChunk delta, ref bool roundStreamedText, ref bool hasStreamedTextBefore)
    {
        if (string.IsNullOrWhiteSpace(delta.Content))
            return false;

        var needsSeparator = !roundStreamedText && hasStreamedTextBefore;
        roundStreamedText = true;
        hasStreamedTextBefore = true;
        return needsSeparator;
    }

    private static string GetDisplayName(ToolCallingLoopContext context, string toolName) => context.Offer.Find(toolName)?.Implementation.GetDisplayName() ?? toolName;
}