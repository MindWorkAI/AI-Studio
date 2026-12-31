namespace AIStudio.Tests.Tools.Web;

/// <summary>
/// A clock which only moves when a test says so, together with the timers which wait for it.
/// </summary>
internal sealed class ManualClock : TimeProvider
{
    private static readonly TimeSpan PATIENCE = TimeSpan.FromSeconds(10);

    private readonly Lock clockLock = new();
    private readonly List<ManualTimer> timers = [];
    private DateTimeOffset now = new(2026, 12, 31, 12, 0, 0, TimeSpan.Zero);

    public override long TimestampFrequency => TimeSpan.TicksPerSecond;

    public override long GetTimestamp() => this.GetUtcNow().UtcTicks;

    public override DateTimeOffset GetUtcNow()
    {
        lock (this.clockLock)
            return this.now;
    }

    public override ITimer CreateTimer(TimerCallback callback, object? state, TimeSpan dueTime, TimeSpan period)
    {
        var timer = new ManualTimer(this, () => callback(state));
        timer.Change(dueTime, period);
        return timer;
    }

    /// <summary>
    /// Moves the clock and fires every timer which is due by then, the earliest first.
    /// </summary>
    public void Advance(TimeSpan duration)
    {
        var target = this.GetUtcNow() + duration;
        while (true)
        {
            ManualTimer? next;
            lock (this.clockLock)
            {
                next = this.timers.Where(timer => timer.DueAt <= target).MinBy(timer => timer.DueAt);
                this.now = next?.DueAt ?? target;
                if (next is null)
                    return;

                this.timers.Remove(next);
            }

            next.Fire();
        }
    }

    /// <summary>
    /// Waits until somebody waits for this clock for no longer than the given time.
    /// </summary>
    /// <remarks>
    /// Whoever was woken up goes on in a thread of its own, so a test which moves the clock right away would be too early.
    /// </remarks>
    public void WaitForTimer(TimeSpan within) => Assert.That(SpinWait.SpinUntil(() => this.HasTimer(within), PATIENCE), Is.True, "Nobody waits for the clock.");

    private bool HasTimer(TimeSpan within)
    {
        lock (this.clockLock)
            return this.timers.Any(timer => timer.DueAt - this.now <= within);
    }

    private void Schedule(ManualTimer timer, TimeSpan dueTime)
    {
        lock (this.clockLock)
        {
            this.timers.Remove(timer);
            if (dueTime == Timeout.InfiniteTimeSpan)
                return;

            timer.DueAt = this.now + dueTime;
            this.timers.Add(timer);
        }
    }

    /// <summary>
    /// A timer which fires once. Nothing under test repeats one.
    /// </summary>
    private sealed class ManualTimer(ManualClock clock, Action callback) : ITimer
    {
        public DateTimeOffset DueAt { get; set; }

        public void Fire() => callback();

        public bool Change(TimeSpan dueTime, TimeSpan period)
        {
            clock.Schedule(this, dueTime);
            return true;
        }

        public void Dispose() => clock.Schedule(this, Timeout.InfiniteTimeSpan);

        public ValueTask DisposeAsync()
        {
            this.Dispose();
            return ValueTask.CompletedTask;
        }
    }
}