using AIStudio.Tools.ToolCallingSystem.Harness;

namespace AIStudio.Tests.Tools.ToolCalling.Harness;

/// <summary>
/// Keeps every report of a run.
/// </summary>
internal sealed class RecordingObserver : IToolCallingObserver
{
    /// <summary>
    /// The reports about the requests, in the order they came.
    /// </summary>
    public List<ToolCallingRequestReport> Requests { get; } = [];

    /// <summary>
    /// The reports about the tool calls, in the order they came.
    /// </summary>
    public List<ToolCallReport> ToolCalls { get; } = [];

    /// <summary>
    /// What became of the requests, the tool calls, and the run, in the order the reports came.
    /// </summary>
    public List<string> Outcomes { get; } = [];

    /// <inheritdoc />
    public Task OnRequestEndedAsync(ToolCallingRequestReport report)
    {
        this.Requests.Add(report);
        this.Outcomes.Add($"request {report.Outcome}");
        return Task.CompletedTask;
    }

    /// <inheritdoc />
    public Task OnToolCallEndedAsync(ToolCallReport report)
    {
        this.ToolCalls.Add(report);
        this.Outcomes.Add($"tool {report.Status}");
        return Task.CompletedTask;
    }

    /// <inheritdoc />
    public Task OnRunEndedAsync(ToolCallingRunOutcome outcome)
    {
        this.Outcomes.Add($"run {outcome}");
        return Task.CompletedTask;
    }
}