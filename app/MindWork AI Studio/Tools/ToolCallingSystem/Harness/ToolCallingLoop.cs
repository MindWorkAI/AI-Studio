using System.Runtime.CompilerServices;

using AIStudio.Chat;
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
    
    /// <inheritdoc />
    public async IAsyncEnumerable<ContentStreamChunk> RunAsync(
        IToolCallingProviderAdapter adapter,
        ToolCallingLoopContext context,
        [EnumeratorCancellation] CancellationToken token = default)
    {
        var toolCallCount = 0;
        var toolResultCharacterCount = 0L;
        var toolSources = new List<Source>();
        var toolPassages = new List<SourcePassage>();
        var hasStreamedTextBefore = false;
        var isFirstRound = true;

        while (true)
        {
            //
            // Both limits end the conversation the same way: the model is told that it has no
            // tools left and is asked for its best answer from what it already has.
            //
            var finalResponseInstruction = ToolSelectionRules.GetToolCallsUnavailableInstruction(toolCallCount, toolResultCharacterCount);
            var finalResponseRequired = finalResponseInstruction is not null;

            ToolCallingRound? round = null;
            var roundStreamedText = false;

            // Of a run of deltas which only say that the model thinks, the first one is enough, see ContentStreamChunk.IsOnlyThinking:
            var isThinkingAnnounced = false;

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
            var passesOnUsage = isFirstRound;
            isFirstRound = false;

            //
            // The model's words go out while the round is still running. That includes what it
            // writes before a tool call -- "let me look that up" -- which used to be dropped on
            // the floor because only the round's outcome was ever shown.
            //
            await foreach (var streamEvent in adapter.ExecuteRoundAsync(finalResponseInstruction, !finalResponseRequired, token))
            {
                if (streamEvent.Kind is ToolCallingStreamEventKind.ROUND_COMPLETED)
                {
                    round = streamEvent.Round;
                    continue;
                }
                
                if (streamEvent.Delta is null)
                    continue;

                var delta = thinking.Separate(streamEvent.Delta);
                if (!passesOnUsage && delta.Usage.IsKnown)
                {
                    // A delta which carried nothing but the usage has nothing left to hand over:
                    if (delta.Content.Length is 0 && delta.Sources.Count is 0 && !delta.IsReasoning)
                        continue;

                    delta = delta with { Usage = TokenUsage.UNKNOWN };
                }

                var isOnlyThinking = delta.IsOnlyThinking;
                if (isOnlyThinking && isThinkingAnnounced)
                    continue;

                isThinkingAnnounced = isOnlyThinking;
                if (NeedsSeparatorBefore(delta, ref roundStreamedText, ref hasStreamedTextBefore))
                    yield return new ContentStreamChunk(ROUND_TEXT_SEPARATOR, []);

                yield return delta;
            }

            // What the separator held back, because it might have become a marker, is answer after all:
            if (thinking.Complete() is { } heldBack)
            {
                if (NeedsSeparatorBefore(heldBack, ref roundStreamedText, ref hasStreamedTextBefore))
                    yield return new ContentStreamChunk(ROUND_TEXT_SEPARATOR, []);

                yield return heldBack;
            }

            //
            // No outcome means the round failed: its request errored out, or a timeout or a broken
            // connection cut off its stream. The stream reader has told the user about it already.
            // The answer keeps what was written so far, and with it what the tools of the earlier
            // rounds contributed.
            //
            // A stop ends the answer the same way, whether it cut off the stream or came after the
            // provider closed it, before the round is acted on. A stop is no error: a round without
            // text and without calls is then no invalid answer of the provider, a round it cut off
            // no early end to report, and a call of this round must not run after the user said stop.
            //
            if (round is null || token.IsCancellationRequested)
            {
                await context.ResetToolRuntimeStatusAsync();
                if (toolSources.Count > 0 || toolPassages.Count > 0)
                    yield return WithWhatTheToolsContributed(string.Empty);

                yield break;
            }
            
            // A round which only thought gave no answer, even though its text is not empty:
            var roundAnswered = roundStreamedText || round.TextOutput.HasTextBeyondThinkTags;
            if (round.Sources.Count > 0)
            {
                toolSources.MergeSources(round.Sources);
                context.CurrentAssistantContent?.KeepWhatTheToolsContributed(WithWhatTheToolsContributed(string.Empty));
            }

            //
            // A round which ended before the model finished it would look like a finished answer:
            // its text is on screen, and nothing says that more was coming. So the user hears why
            // it stopped, the answer keeps why on its last chunk, and the conversation ends with
            // what was written so far. Its tool calls are not run, because their arguments may be
            // cut off as well. A stop of the user never gets here, see above.
            //
            if (round.End is not ToolCallingRoundEnd.COMPLETE)
            {
                await context.ResetToolRuntimeStatusAsync();
                logger.LogError(
                    "Answer ended early: {RoundEnd}. ProviderInstanceName={ProviderInstanceName}, ProviderType={ProviderType}, ModelId={ModelId}, ToolCallCount={ToolCallCount}, HasText={HasText}",
                    round.End,
                    context.ProviderInstanceName,
                    context.ProviderType,
                    context.ModelId,
                    toolCallCount,
                    hasStreamedTextBefore);

                await ToolCallingMessages.SendAnswerEndedEarlyAsync(round.End, context.ProviderInstanceName);
                yield return WithWhatTheToolsContributed(string.Empty) with { End = round.End };
                yield break;
            }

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
                await context.ResetToolRuntimeStatusAsync();
                yield return WithWhatTheToolsContributed(unanswerable.Content);
                yield break;
            }

            if (finalResponseRequired)
            {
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
                await context.ResetToolRuntimeStatusAsync();
                if (roundAnswered)
                {
                    yield return WithWhatTheToolsContributed(string.Empty);
                    yield break;
                }

                if (toolCallCount > 0)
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

            try
            {
                var validToolNames = round.Calls
                    .Where(call => call.IsValid)
                    .Select(call => GetDisplayName(context, call.ToolName))
                    .ToList();

                if (validToolNames.Count > 0)
                    await context.ShowToolRuntimeStatusAsync(validToolNames);

                // The model's turn has to be recorded before its results, or the provider sees
                // results for a turn it does not know about:
                adapter.RecordAssistantTurn();
                await context.PublishPendingToolConversationAsync(adapter);

                foreach (var call in round.Calls)
                {
                    if (!call.IsValid)
                    {
                        toolCallCount++;
                        var invalid = context.ToolExecutor.CreateInvalidToolCallResult(call.CallId, toolCallCount);
                        toolResultCharacterCount += invalid.Content.Length;
                        await context.AddToolInvocationAsync(invalid.Trace);
                        adapter.RecordToolResult(call.CallId, invalid.Content, isError: true);
                        await context.PublishPendingToolConversationAsync(adapter);
                        continue;
                    }

                    //
                    // The limits are checked again per call, because one round may ask for
                    // several tools and the earlier ones can exhaust the budget:
                    //
                    var callsUnavailableInstruction = ToolSelectionRules.GetToolCallsUnavailableInstruction(toolCallCount, toolResultCharacterCount);
                    if (callsUnavailableInstruction is not null)
                    {
                        adapter.RecordToolResult(call.CallId, callsUnavailableInstruction);
                        await context.PublishPendingToolConversationAsync(adapter);
                        continue;
                    }

                    toolCallCount++;

                    //
                    // Some calls run only once the user confirmed them, see ToolApprovalRules. A
                    // declined call counts towards the limit as well, so a model which asks again
                    // and again cannot keep the user clicking forever. A tool which is not runnable
                    // here needs no confirmation, since the executor refuses it anyway:
                    //
                    var (definition, implementation) = FindRunnableTool(context, call.ToolName);
                    var approval = implementation is null
                        ? ToolCallApproval.NOT_NEEDED
                        : await context.ApproveToolCallAsync(definition, implementation, call.ArgumentsJson, token);

                    if (implementation is not null && approval.DeclinedMessage is { } declinedMessage)
                    {
                        var declined = context.ToolExecutor.CreateDeclinedResult(call.CallId, definition, implementation, call.ArgumentsJson, toolCallCount, declinedMessage, approval.Decision);
                        toolResultCharacterCount += declined.Content.Length;
                        await context.AddToolInvocationAsync(declined.Trace);
                        adapter.RecordToolResult(call.CallId, declined.Content, isError: true);
                        await context.PublishPendingToolConversationAsync(adapter);
                        continue;
                    }

                    //
                    // The user may have changed the call before allowing it, e.g., chosen another folder
                    // to search. It runs as changed, and the model reads so before the result, since it
                    // would take the result for the answer to the arguments it sent:
                    //
                    var changedArgumentsJson = approval.ChangedArgumentsJson;
                    var outcome = await context.ToolExecutor.ExecuteAsync(
                        call.CallId,
                        call.ToolName,
                        changedArgumentsJson ?? call.ArgumentsJson,
                        context.RunnableTools,
                        context.Provider,
                        context.ChatThread,
                        toolCallCount,
                        context.ProviderSettings,
                        token);

                    // The answer keeps saying that the user allowed what the tool sent:
                    outcome.Trace.Approval = approval.Decision;

                    var resultForModel = changedArgumentsJson is null ? outcome.Content : ToolApprovalRules.WithArgumentsChangedByUser(changedArgumentsJson, outcome.Content);
                    toolResultCharacterCount += outcome.ResultBudgetCharacters + resultForModel.Length - outcome.Content.Length;
                    context.KeepAttachmentsFromTools(outcome.Attachments);
                    context.ChatThread.RequireProviderConfidence(outcome.RequiredProviderConfidence);
                    context.ChatThread.RequireDataSecurity(outcome.RequiredDataSecurity);
                    context.ChatThread.RequireOutboundDataRestriction(outcome.RequiredOutboundDataRestriction);
                    context.ChatThread.RuntimeWebAddressesFromTools.UnionWith(outcome.ReturnedWebAddresses);
                    context.CurrentAssistantContent?.KeepWebAddressesFromTools(outcome.ReturnedWebAddresses);
                    toolSources.MergeSources(outcome.Sources);
                    toolPassages.MergePassages(outcome.Passages);
                    context.CurrentAssistantContent?.KeepWhatTheToolsContributed(WithWhatTheToolsContributed(string.Empty));
                    await context.AddToolInvocationAsync(outcome.Trace);

                    // A blocked call counts as a failure towards the model as much as an errored
                    // one does: in both cases it did not get the data it asked for.
                    adapter.RecordToolResult(call.CallId, resultForModel, outcome.Trace.Status is not ToolInvocationTraceStatus.SUCCESS);
                    await context.PublishPendingToolConversationAsync(adapter);
                }
            }
            finally
            {
                await context.ResetToolRuntimeStatusAsync();
            }
        }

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

    private static string GetDisplayName(ToolCallingLoopContext context, string toolName) => FindRunnableTool(context, toolName).Implementation?.GetDisplayName() ?? toolName;

    private static (ToolDefinition Definition, IToolImplementation Implementation) FindRunnableTool(ToolCallingLoopContext context, string toolName) => context.RunnableTools
            .FirstOrDefault(tool => tool.Definition.Function.Name.Equals(toolName, StringComparison.Ordinal));
}