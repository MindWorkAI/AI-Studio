using AIStudio.Provider;

namespace AIStudio.Tools.ToolCallingSystem.Harness;

/// <summary>
/// Collects what one run of the tool calling loop does, and reports it to the observer of its caller.
/// </summary>
/// <remarks>
/// Without an observer, as in the chat, it reports to nobody, so the loop needs no second way for that.
/// </remarks>
/// <param name="context">The run.</param>
/// <param name="logger">The logger of the loop.</param>
internal sealed class ToolCallingRecorder(ToolCallingLoopContext context, ILogger logger)
{
    private readonly IToolCallingObserver? observer = context.Policy.Observer;
    private readonly ModelRequestTracker tracker = context.RequestTracker;

    private bool isRequestOpen;
    private int round;
    private int attempt;
    private bool isLastRound;
    private int? promptTokens;
    private ModelRequestFailure? failure;

    /// <summary>
    /// How the run ends. Until the loop says otherwise, nobody read it to its end, which is what a stop looks like.
    /// </summary>
    public ToolCallingRunOutcome RunOutcome { get; set; } = ToolCallingRunOutcome.STOPPED;

    /// <summary>
    /// Starts to measure the next request to the model.
    /// </summary>
    /// <param name="requestRound">The number of the round.</param>
    /// <param name="requestAttempt">The number of the attempt at this round.</param>
    /// <param name="requestIsLastRound">Whether the model may call no tool anymore.</param>
    public void BeginRequest(int requestRound, int requestAttempt, bool requestIsLastRound)
    {
        this.isRequestOpen = true;
        this.round = requestRound;
        this.attempt = requestAttempt;
        this.isLastRound = requestIsLastRound;
        this.promptTokens = null;
        this.tracker.Start();
    }

    /// <summary>
    /// Takes what a piece of text says about the request.
    /// </summary>
    /// <param name="delta">The piece, after the thinking was taken out of it, cf. InlineThinkingSeparator.</param>
    public void Observe(ContentStreamChunk delta)
    {
        if (delta.Usage.IsKnown)
            this.promptTokens = delta.Usage.PromptTokens;

        // One piece may bring both, and the model thinks before it writes:
        if (delta.IsReasoning)
            this.tracker.Think();

        if (delta.Content.Length > 0)
            this.tracker.Write();
    }

    /// <summary>
    /// Ends the measurement of the request, before anything else of the loop takes its time.
    /// </summary>
    public void EndStream() => this.tracker.Stop();

    /// <summary>
    /// Reports the request which was started last, once.
    /// </summary>
    /// <param name="outcome">What became of it.</param>
    /// <param name="earlyEnd">Why the provider ended the answer early, if it did.</param>
    public async Task ReportRequestAsync(ToolCallingRequestOutcome outcome, EarlyAnswerEnd? earlyEnd = null)
    {
        if (!this.isRequestOpen)
            return;

        this.isRequestOpen = false;

        // First, since an exception may have ended the request while it waited for its next attempt:
        var times = this.tracker.Stop();
        var report = new ToolCallingRequestReport(this.round, this.attempt, this.isLastRound)
        {
            Outcome = outcome,
            EarlyEnd = earlyEnd,
            Failure = outcome is ToolCallingRequestOutcome.FAILED ? this.failure ?? this.tracker.Failure ?? ModelRequestFailure.UNKNOWN : null,
            FailedAttempts = this.tracker.FailedAttempts,
            PromptTokens = this.promptTokens,
            OutputUsage = this.tracker.OutputUsage,
            Times = times,
            ServerTimings = this.tracker.ServerTimings,
        };

        await this.ReportAsync(receiver => receiver.OnRequestEndedAsync(report));
    }

    /// <summary>
    /// Reports a tool call.
    /// </summary>
    /// <param name="trace">The call, as the answer lists it.</param>
    /// <param name="resultCharacters">How many characters the model got to read.</param>
    /// <param name="duration">How long the tool worked, or null when it did not run.</param>
    /// <param name="offloadId">The ID under which the whole result is stored, if it is.</param>
    public Task ReportToolCallAsync(ToolInvocationTrace trace, int resultCharacters, TimeSpan? duration = null, string? offloadId = null) =>
        this.ReportAsync(receiver => receiver.OnToolCallEndedAsync(new(this.round, trace.ToolCallId, trace.ToolId, trace.Status, duration, resultCharacters, offloadId)));

    /// <summary>
    /// Notes the exception which leaves the loop.
    /// </summary>
    /// <param name="exception">The exception.</param>
    /// <param name="isStopped">Whether the user stopped the run, which the exception then only carries out.</param>
    public void Fail(Exception exception, bool isStopped)
    {
        this.RunOutcome = isStopped ? ToolCallingRunOutcome.STOPPED : ToolCallingRunOutcome.FAILED;
        this.failure = isStopped ? null : ModelRequestFailure.Of(exception);
    }

    /// <summary>
    /// Reports the end of the run, and before that a request which was still open.
    /// </summary>
    public async Task EndRunAsync()
    {
        await this.ReportRequestAsync(this.failure is null ? ToolCallingRequestOutcome.STOPPED : ToolCallingRequestOutcome.FAILED);
        await this.ReportAsync(receiver => receiver.OnRunEndedAsync(this.RunOutcome));
    }

    /// <summary>
    /// Hands a report over. Whoever only watches must not end the answer, so its failure goes to the log.
    /// </summary>
    private async Task ReportAsync(Func<IToolCallingObserver, Task> reportAsync)
    {
        if (this.observer is null)
            return;

        try
        {
            await reportAsync(this.observer);
        }
        catch (Exception exception)
        {
            logger.LogError(exception, "The observer of a tool calling run failed to take a report. ProviderInstanceName={ProviderInstanceName}, ProviderType={ProviderType}, ModelId={ModelId}", context.ProviderInstanceName, context.ProviderType, context.ModelId);
        }
    }
}