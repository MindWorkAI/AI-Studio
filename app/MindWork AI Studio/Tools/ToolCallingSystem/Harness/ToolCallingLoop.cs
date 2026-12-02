using System.Runtime.CompilerServices;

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
            var finalResponseInstruction = ToolSelectionRules.GetToolCallsUnavailableInstruction(toolCallCount, toolResultCharacterCount);
            var finalResponseRequired = finalResponseInstruction is not null;

            ToolCallingRound? round = null;
            var roundStreamedText = false;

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

                var delta = streamEvent.Delta;
                if (!passesOnUsage && delta.Usage.IsKnown)
                {
                    // A delta which carried nothing but the usage has nothing left to hand over:
                    if (delta.Content.Length is 0 && delta.Sources.Count is 0)
                        continue;

                    delta = delta with { Usage = TokenUsage.UNKNOWN };
                }

                if (!string.IsNullOrWhiteSpace(delta.Content))
                {
                    //
                    // The separator goes out once the new round actually has something to say:
                    // otherwise it would trail a round which only called a tool.
                    //
                    if (!roundStreamedText && hasStreamedTextBefore)
                        yield return new ContentStreamChunk(ROUND_TEXT_SEPARATOR, []);

                    roundStreamedText = true;
                    hasStreamedTextBefore = true;
                }

                yield return delta;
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
                await context.ResetToolRuntimeStatusAsync();
                if (toolSources.Count > 0 || toolPassages.Count > 0)
                    yield return WithWhatTheToolsContributed(string.Empty);

                yield break;
            }
            
            var roundAnswered = roundStreamedText || !string.IsNullOrWhiteSpace(round.TextOutput) || hasShownChart;
            toolSources.MergeSources(round.Sources);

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
                    var outcome = await context.ToolExecutor.ExecuteAsync(
                        call.CallId,
                        call.ToolName,
                        call.ArgumentsJson,
                        context.RunnableTools,
                        context.Provider,
                        context.ChatThread,
                        toolCallCount,
                        token);

                    toolResultCharacterCount += outcome.Content.Length;
                    context.ChatThread.RequireProviderConfidence(outcome.RequiredProviderConfidence);
                    context.ChatThread.RequireDataSecurity(outcome.RequiredDataSecurity);
                    context.ChatThread.RequireOutboundDataRestriction(outcome.RequiredOutboundDataRestriction);
                    context.ChatThread.RuntimeWebAddressesFromTools.UnionWith(outcome.ReturnedWebAddresses);
                    context.CurrentAssistantContent?.KeepWebAddressesFromTools(outcome.ReturnedWebAddresses);
                    toolSources.MergeSources(outcome.Sources);
                    toolPassages.MergePassages(outcome.Passages);
                    await context.AddToolInvocationAsync(outcome.Trace);

                    // A blocked call counts as a failure towards the model as much as an errored
                    // one does: in both cases it did not get the data it asked for.
                    adapter.RecordToolResult(call.CallId, outcome.Content, outcome.Trace.Status is not ToolInvocationTraceStatus.SUCCESS);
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
        // ends, so none of them hands over the sources and forgets the passages.
        //
        ContentStreamChunk WithWhatTheToolsContributed(string content) => new(content, [..toolSources]) { Passages = [..toolPassages] };

        //
        // A notice in place of the answer is marked as such, so that whoever stores the answer as a result can tell
        // the two apart without reading the text:
        //
        ContentStreamChunk WithoutAnswer(string notice) => WithWhatTheToolsContributed(notice) with { EndsWithoutAnswer = true };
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

    private static string GetDisplayName(ToolCallingLoopContext context, string toolName) => context.RunnableTools
            .FirstOrDefault(tool => tool.Definition.Function.Name.Equals(toolName, StringComparison.Ordinal))
            .Implementation?.GetDisplayName() ?? toolName;
}