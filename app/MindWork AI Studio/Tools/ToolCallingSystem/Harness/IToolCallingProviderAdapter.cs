using AIStudio.Provider;

namespace AIStudio.Tools.ToolCallingSystem.Harness;

/// <summary>
/// Translates between the tool calling loop and one provider API's request and response shapes.
/// </summary>
/// <remarks>
/// The loop itself is the same for every provider: ask, execute what was asked for, ask again.
/// What differs is the wire format — Chat Completions puts tool calls in a message and takes
/// results as tool messages, the Responses API uses function call items correlated by call ID,
/// and Anthropic uses content blocks. An adapter hides exactly that difference.<br/><br/>
/// An adapter is stateful and belongs to one streaming call: it accumulates the conversation
/// the next round has to see. Do not share one across calls.
/// </remarks>
public interface IToolCallingProviderAdapter
{
    /// <summary>
    /// Executes one round and streams what the model answers.
    /// </summary>
    /// <remarks>
    /// Every piece of text the model writes travels as a TEXT_DELTA event, including the text it
    /// writes before it calls a tool. The round's outcome carries that text as well, but only so
    /// that the loop can tell an answered round from a silent one -- whatever reaches the user
    /// reaches them through the deltas, and through them only.
    /// </remarks>
    /// <param name="finalResponseInstruction">
    /// When set, the instruction telling the model that no more tools are available. It belongs to
    /// the request of this round only. The adapter decides where it goes: a provider which checks
    /// the thinking of earlier rounds against the system prompt gets it as a message at the end.
    /// </param>
    /// <param name="mayCallTools">
    /// Whether the model may call tools in this round. When it may not, the adapter decides whether
    /// the request leaves the tools out or keeps them and forbids their use.
    /// </param>
    /// <param name="token">The cancellation token.</param>
    /// <returns>
    /// The events of this round: any number of TEXT_DELTA events, closed by one ROUND_COMPLETED
    /// event carrying the outcome, or by one ROUND_DISCARDED event. A stream which ends without
    /// such a closing event is a failed round: its request failed, or a stop, a timeout, or a broken
    /// connection cut off its stream. It ends the loop without an error message, because the user
    /// has already been told what went wrong, and a stop is no error.<br/><br/>
    /// An adapter therefore completes a round only from a stream which the provider closed, cf.
    /// <see cref="ServerSentEventStreamEnd"/>, never from whatever arrived before the stream was cut
    /// off. Such a round would have the loop report a model which said nothing, or run a call which
    /// the user no longer wants.<br/><br/>
    /// When the provider ended the answer before the model was done with it, e.g., at the maximum
    /// length, the outcome says so in ToolCallingRound.EarlyEnd. The adapter still hands over every
    /// call it received, also one which looks complete: the loop runs none of them.<br/><br/>
    /// ROUND_DISCARDED says that the provider closed the stream but called its answer unusable. The
    /// adapter then forgets that answer, so that nothing of it is ever sent back, and the loop may
    /// ask for the round once more with the same arguments. That has to send the very same request:
    /// a provider may refuse one whose tools or system prompt changed after the model thought about
    /// them.
    /// </returns>
    public IAsyncEnumerable<ToolCallingStreamEvent> ExecuteRoundAsync(string? finalResponseInstruction, bool mayCallTools, CancellationToken token = default);

    /// <summary>
    /// Records the model's turn from the round just executed, so that the next round sees it.
    /// </summary>
    /// <remarks>
    /// Called before any tool result of that round is recorded. What exactly has to be kept is
    /// the adapter's business: Chat Completions needs the assistant message with its tool calls,
    /// while the Responses API needs every output item, including reasoning items, or it refuses
    /// to continue.
    /// </remarks>
    public void RecordAssistantTurn();

    /// <summary>
    /// Records the result of one tool call so that the next round sees it.
    /// </summary>
    /// <param name="callId">The ID of the call this result belongs to.</param>
    /// <param name="content">The result as the model should see it.</param>
    /// <param name="isError">
    /// Whether the tool failed instead of returning a result. Only some APIs can express this;
    /// the others carry the failure in the content, which is where it has to be legible anyway.
    /// </param>
    public void RecordToolResult(string callId, string content, bool isError = false);

    /// <summary>
    /// Records the result of one call which loaded tools, so that the model knows them from the next round on.
    /// </summary>
    /// <remarks>
    /// Takes the place of RecordToolResult for this call. How the tools reach the model is the
    /// adapter's business as well: some models take a longer list of tools in the middle of an
    /// answer, while others refuse it, or forget what they thought before, see ToolLoading.<br/><br/>
    /// Whatever the adapter changes, a request it sent before is still the beginning of the next
    /// one for a model which checks that.
    /// </remarks>
    /// <param name="callId">The ID of the call this result belongs to.</param>
    /// <param name="content">What the model should read about the tools.</param>
    /// <param name="loadedTools">The tools which the model did not know before, at least one, as ToolOffer.Load returned them.</param>
    public void RecordLoadedTools(string callId, string content, IReadOnlyList<RunnableTool> loadedTools);

    /// <summary>
    /// The texts which everything recorded so far adds to the request of every following round.
    /// </summary>
    /// <remarks>
    /// Kept by the adapter rather than by the loop, because the adapter is the only place which
    /// knows what actually travels. The loop hands over arguments and results and would count
    /// those; what the Responses API additionally demands back -- its reasoning items -- never
    /// passes through the loop at all, and a conversation whose largest part is invisible is the
    /// very thing this is here to rule out.<br/><br/>
    /// The definitions of loaded tools are missing here: ToolOffer.ToolsInContext knows them.<br/><br/>
    /// These texts exist for as long as the adapter does, which is one streaming call. Nothing of
    /// this reaches the next request the user sends: the accumulated conversation goes away with
    /// the adapter.
    /// </remarks>
    public IReadOnlyList<string> RecordedRequestTexts { get; }

    /// <summary>
    /// Names the tracker to which the adapter reports what no event carries: when the model begins to think or to write a
    /// tool call, and what the provider says about the output and its own times.
    /// </summary>
    /// <remarks>
    /// Called once, before the first round. Nothing of it reaches the answer, so an adapter which leaves it out only lacks
    /// these values in the reports, see IToolCallingObserver.
    /// </remarks>
    /// <param name="tracker">The tracker of the run.</param>
    public void ReportTo(ModelRequestTracker tracker)
    {
    }
}