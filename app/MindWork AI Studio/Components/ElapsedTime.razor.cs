using Microsoft.AspNetCore.Components;

namespace AIStudio.Components;

/// <summary>
/// Shows how long something has been running, counting up every second.
/// </summary>
/// <remarks>
/// A model which thinks for minutes shows nothing for just as long, and the time is what tells the user
/// that it still works. The component owns its timer and renders only itself, not the page around it:
/// an assistant would otherwise render its entire form every second.<br/><br/>
///
/// The timer looks four times a second and renders only when the time it shows changes. One tick per
/// second would run beside the second of the start, and a tick which comes late, while the server is
/// busy with a streamed answer, would show one second twice and skip the next.
/// </remarks>
public partial class ElapsedTime : MSGComponentBase
{
    private static readonly TimeSpan TICK_INTERVAL = TimeSpan.FromMilliseconds(250);

    /// <summary>
    /// Keeps a number and its unit together, see <see cref="Format"/>.
    /// </summary>
    private const char NO_BREAK_SPACE = '\u00A0';

    /// <summary>
    /// When it started.
    /// </summary>
    [Parameter]
    public DateTimeOffset Start { get; set; }

    /// <summary>Stops counting.</summary>
    private readonly CancellationTokenSource tickCancellation = new();

    /// <summary>
    /// The time as it is shown, so that the timer renders only when it changes.
    /// </summary>
    private string shownTime = string.Empty;

    /// <summary>
    /// The time to show now.
    /// </summary>
    private string CurrentTime => Format(DateTimeOffset.Now - this.Start);

    #region Overrides of ComponentBase

    protected override async Task OnInitializedAsync()
    {
        // Taken before the first await: Blazor may dispose the component meanwhile, see "Loops of a component" in app/AGENTS.md:
        var tickToken = this.tickCancellation.Token;
        await base.OnInitializedAsync();
        if (!tickToken.IsCancellationRequested)
            this.TickAsync(tickToken).Observe($"{nameof(ElapsedTime)}: counting the elapsed time");
    }

    #endregion

    #region Overrides of MSGComponentBase

    protected override void DisposeResources()
    {
        this.tickCancellation.Cancel();
        this.tickCancellation.Dispose();
        base.DisposeResources();
    }

    #endregion

    /// <summary>
    /// Writes a time span in its units, from the largest one it reaches down to the seconds, and leaves out
    /// every unit which is zero, such as 8 s, 1 min 12 s, 2 min, or 1 h 3 min 4 s.
    /// </summary>
    /// <remarks>
    /// The units are the symbols of the SI, which read the same in every language. A number keeps its unit
    /// on the same line.
    /// </remarks>
    /// <param name="elapsed">The time span; a negative one, e.g., after the clock was set back, counts as none.</param>
    /// <returns>The time span, such as 8 s or 1 min 12 s.</returns>
    internal static string Format(TimeSpan elapsed)
    {
        if (elapsed < TimeSpan.Zero)
            elapsed = TimeSpan.Zero;

        var parts = new List<string>(3);
        var hours = (int)elapsed.TotalHours;
        if (hours > 0)
            parts.Add($"{hours}{NO_BREAK_SPACE}h");

        if (elapsed.Minutes > 0)
            parts.Add($"{elapsed.Minutes}{NO_BREAK_SPACE}min");

        if (elapsed.Seconds > 0 || parts.Count is 0)
            parts.Add($"{elapsed.Seconds}{NO_BREAK_SPACE}s");

        return string.Join(' ', parts);
    }

    private async Task TickAsync(CancellationToken token)
    {
        using var timer = new PeriodicTimer(TICK_INTERVAL);
        try
        {
            while (await timer.WaitForNextTickAsync(token))
            {
                if (this.CurrentTime != this.shownTime)
                    await this.InvokeAsync(this.StateHasChanged);
            }
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested)
        {
        }
    }
}