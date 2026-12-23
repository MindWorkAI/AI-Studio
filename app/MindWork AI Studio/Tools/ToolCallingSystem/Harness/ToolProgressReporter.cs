using AIStudio.Chat;
using AIStudio.Tools.PluginSystem;

namespace AIStudio.Tools.ToolCallingSystem.Harness;

/// <summary>
/// Shows how far one running tool call has got, below the line which names the tool.
/// </summary>
/// <remarks>
/// A tool reports as often as it likes: a new phase shows at once, a new share of the same phase at most once per second.
/// Only the block of the answer renders for it. The chat around it does not, since that counts the tokens of the whole
/// conversation again, see ToolCallingLoopContext, and a progress never reaches the model.<br/><br/>
/// Once the call is over, the reporter takes its line away and ignores whatever still arrives, so the next tool of the round
/// never shows the progress of the one before.
/// </remarks>
/// <param name="content">The answer the tool runs for, or null when nobody sees the call, as in an assistant.</param>
/// <param name="timeProvider">Tells the time between two reports.</param>
public sealed class ToolProgressReporter(ContentText? content, TimeProvider timeProvider) : IDisposable
{
    private static readonly TimeSpan MIN_TIME_BETWEEN_SHARES = TimeSpan.FromSeconds(1);

    private readonly Lock reportLock = new();

    private string shownPhase = string.Empty;

    private long shownAt;

    private bool isOver;

    /// <summary>
    /// Takes in how far the tool has got.
    /// </summary>
    /// <param name="progress">The progress.</param>
    public void Report(ToolProgress progress)
    {
        if (content is null)
            return;

        lock (this.reportLock)
        {
            if (this.isOver)
                return;

            if (progress.Phase == this.shownPhase && timeProvider.GetElapsedTime(this.shownAt) < MIN_TIME_BETWEEN_SHARES)
                return;

            this.shownPhase = progress.Phase;
            this.shownAt = timeProvider.GetTimestamp();
            content.ToolRuntimeStatus.Progress = Describe(progress);
        }

        content.StreamingEvent().Observe("showing the progress of a tool");
    }

    /// <summary>
    /// Ends the progress together with the call.
    /// </summary>
    /// <remarks>
    /// Renders nothing itself, since the loop announces the finished call right afterward.
    /// </remarks>
    public void Dispose()
    {
        lock (this.reportLock)
        {
            this.isOver = true;
            content?.ToolRuntimeStatus.Progress = string.Empty;
        }
    }

    private static string Describe(ToolProgress progress) => progress.Share is { } share
        ? $"{progress.Phase} ({Math.Clamp(share, 0, 1).ToString("P0", I18N.I.Culture)})"
        : progress.Phase;
}