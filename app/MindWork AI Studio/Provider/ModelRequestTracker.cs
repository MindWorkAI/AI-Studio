namespace AIStudio.Provider;

/// <summary>
/// Measures the requests of a run, one after the other, and keeps what their provider said about each.
/// </summary>
/// <remarks>
/// The tool calling loop starts and ends each measurement, since only it knows which request this is. In between, everyone
/// says what they see: the loop the text and the thinking, the adapter the tool calls and the numbers of the provider.
/// </remarks>
/// <param name="clock">The clock which measures the requests.</param>
public sealed class ModelRequestTracker(TimeProvider clock)
{
    private long startedAt;
    private TimeSpan phaseStartedAt;
    private Phase phase = Phase.NONE;
    private TimeSpan prefill;
    private TimeSpan? thinking;
    private TimeSpan? writing;
    private OutputTokenUsage reportedUsage;

    /// <summary>
    /// The clock which measures the requests, for whoever measures something next to them.
    /// </summary>
    public TimeProvider Clock => clock;

    /// <summary>
    /// What the provider said the model wrote, without the zeros which the answer itself proves wrong.
    /// </summary>
    public OutputTokenUsage OutputUsage => this.reportedUsage.WithoutDisprovedZeros(hasOutput: this.thinking is not null || this.writing is not null, hasThinking: this.thinking is not null);

    /// <summary>
    /// What the server said about its own times.
    /// </summary>
    public ServerTimings ServerTimings { get; private set; }

    /// <summary>
    /// Starts to measure the next request.
    /// </summary>
    public void Start()
    {
        this.startedAt = clock.GetTimestamp();
        this.phaseStartedAt = TimeSpan.Zero;
        this.prefill = TimeSpan.Zero;
        this.thinking = null;
        this.writing = null;
        this.reportedUsage = OutputTokenUsage.UNKNOWN;
        this.ServerTimings = ServerTimings.UNKNOWN;
        this.phase = Phase.PREFILL;
    }

    /// <summary>
    /// Notes that the model thinks.
    /// </summary>
    public void Think()
    {
        if (this.phase is Phase.NONE)
            return;

        this.Enter(Phase.THINKING);
        this.thinking ??= TimeSpan.Zero;
    }

    /// <summary>
    /// Notes that the model writes text or a tool call.
    /// </summary>
    public void Write()
    {
        if (this.phase is Phase.NONE)
            return;

        this.Enter(Phase.WRITING);
        this.writing ??= TimeSpan.Zero;
    }

    /// <summary>
    /// Keeps what the provider has said so far about this request. What it says last counts.
    /// </summary>
    /// <param name="outputUsage">What the model wrote, UNKNOWN when nobody said so.</param>
    /// <param name="serverTimings">The times of the server, UNKNOWN when it stated none.</param>
    public void Report(OutputTokenUsage outputUsage, ServerTimings serverTimings = default)
    {
        this.reportedUsage = outputUsage;
        this.ServerTimings = serverTimings;
    }

    /// <summary>
    /// Ends the measurement. Whatever happens afterward takes none of its time.
    /// </summary>
    /// <returns>The times of the request.</returns>
    public ModelRequestTimes Stop()
    {
        this.Enter(Phase.NONE);
        return new(this.phaseStartedAt, this.prefill, this.thinking, this.writing);
    }

    /// <summary>
    /// Counts the time since the last change for the phase which ends.
    /// </summary>
    /// <remarks>
    /// Every phase counts from the start of the request, so that no rounding keeps them from adding up to the total.
    /// </remarks>
    private void Enter(Phase next)
    {
        if (this.phase == next)
            return;

        var now = clock.GetElapsedTime(this.startedAt);
        var duration = now - this.phaseStartedAt;
        switch (this.phase)
        {
            case Phase.PREFILL:
                this.prefill += duration;
                break;

            case Phase.THINKING:
                this.thinking += duration;
                break;

            case Phase.WRITING:
                this.writing += duration;
                break;
        }

        this.phaseStartedAt = now;
        this.phase = next;
    }

    /// <summary>
    /// What the request spends its time on.
    /// </summary>
    private enum Phase
    {
        /// <summary>
        /// No request is being measured.
        /// </summary>
        NONE,

        PREFILL,
        THINKING,
        WRITING,
    }
}