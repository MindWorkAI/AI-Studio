namespace AIStudio.Tools.ToolCallingSystem.Harness;

/// <summary>
/// Hears what a run of the tool calling loop does, such as how long each request took and what it cost.
/// </summary>
/// <remarks>
/// The run waits for each report to be taken, so none overtakes another. An exception of the observer goes to the log,
/// and the answer goes on.
/// </remarks>
public interface IToolCallingObserver
{
    /// <summary>
    /// A request to the model ended, whatever became of it. An attempt whose answer was thrown away is a request of its own.
    /// </summary>
    /// <param name="report">What happened to the request.</param>
    public Task OnRequestEndedAsync(ToolCallingRequestReport report);

    /// <summary>
    /// A tool call ended, also one which did not run.
    /// </summary>
    /// <remarks>
    /// These are the calls which the answer lists. Calls which only loaded tools, which came after a limit was reached, or
    /// which a stop cut off are missing in both.
    /// </remarks>
    /// <param name="report">What happened to the call.</param>
    public Task OnToolCallEndedAsync(ToolCallReport report);

    /// <summary>
    /// The run is over. No other report follows.
    /// </summary>
    /// <param name="outcome">How it ended, also when an exception left the loop.</param>
    public Task OnRunEndedAsync(ToolCallingRunOutcome outcome);
}