using System.Net;
using System.Net.Http.Headers;

namespace AIStudio.Tools.Web;

/// <summary>
/// Keeps the requests to a service on the web within the limits of its operator.
/// </summary>
/// <remarks>
/// Some services, such as those of scientific databases, answer everybody for free, but only so many requests, and
/// lock out who sends more. All chats and assistants of the app share one gate per service: one request at a time, and a
/// minimum interval between the starts of two requests. Whoever asks waits in line for its turn, one minute at
/// most, and hears why when there is none.<br/><br/>
/// The turn lasts until the response was read as a whole, since a connection stays open that long. Hand every error
/// status to the turn, see ServiceRequestTurn.ReportStatus: a service which refuses more requests is left alone for a
/// while. The gate never repeats a request by itself.<br/><br/>
/// The limits of such services usually count for an IP address, so a whole organization may share them. The gate knows
/// only the requests of this app, and it forgets a pause when the app restarts.
/// </remarks>
/// <param name="interval">The shortest time between the starts of two requests.</param>
/// <param name="timeProvider">Tells the time and waits.</param>
public sealed class ServiceRequestGate(TimeSpan interval, TimeProvider timeProvider)
{
    /// <summary>
    /// How long a request waits for its turn at most.
    /// </summary>
    internal static readonly TimeSpan MAX_WAIT = TimeSpan.FromSeconds(60);

    /// <summary>
    /// How long a service is left alone after it refused access with HTTP 403.
    /// </summary>
    internal static readonly TimeSpan PAUSE_AFTER_FORBIDDEN = TimeSpan.FromHours(1);

    /// <summary>
    /// How long a service is left alone which wants fewer requests without saying for how long.
    /// </summary>
    internal static readonly TimeSpan DEFAULT_PAUSE = TimeSpan.FromSeconds(60);

    /// <summary>
    /// The longest pause a service can ask for. The app may run for weeks, and a wrong date must not lock a service until then.
    /// </summary>
    internal static readonly TimeSpan MAX_PAUSE = TimeSpan.FromDays(1);

    private readonly SemaphoreSlim connection = new(1, 1);
    private readonly Lock stateLock = new();

    // All times count from here, on a clock which nobody can set back:
    private readonly long createdAt = timeProvider.GetTimestamp();

    private TimeSpan nextStart = TimeSpan.Zero;
    private TimeSpan pausedUntil = TimeSpan.Zero;
    private ServiceRequestRefusal pauseReason = ServiceRequestRefusal.SERVICE_ASKED_TO_WAIT;

    private TimeSpan Now => timeProvider.GetElapsedTime(this.createdAt);

    /// <summary>
    /// Waits until the next request may start.
    /// </summary>
    /// <param name="reportWaiting">Called once when the request has to wait, so that the user can be told why nothing happens. Null when nobody looks.</param>
    /// <param name="token">The cancellation token. A request which is cancelled leaves the line at once.</param>
    /// <returns>The turn of the request. Dispose it once the response was read, or no other request ever starts.</returns>
    /// <exception cref="ServiceRequestRefusedException">There is no turn within the longest time to wait.</exception>
    public async Task<ServiceRequestTurn> EnterAsync(Action? reportWaiting, CancellationToken token)
    {
        var waitUntil = this.Now + MAX_WAIT;
        this.RefuseWhenPausedUntil(waitUntil);

        using var waitLimit = new CancellationTokenSource(MAX_WAIT, timeProvider);
        using var waiting = CancellationTokenSource.CreateLinkedTokenSource(token, waitLimit.Token);
        try
        {
            var hasToWait = !await this.connection.WaitAsync(TimeSpan.Zero, token);
            if (hasToWait)
            {
                reportWaiting?.Invoke();
                await this.connection.WaitAsync(waiting.Token);
            }

            try
            {
                await this.WaitForStartAsync(waitUntil, hasToWait ? null : reportWaiting, waiting.Token);
            }
            catch
            {
                this.connection.Release();
                throw;
            }

            return new ServiceRequestTurn(this);
        }
        catch (OperationCanceledException) when (!token.IsCancellationRequested)
        {
            throw new ServiceRequestRefusedException(ServiceRequestRefusal.TOO_MANY_REQUESTS_WAITING, null);
        }
    }

    /// <summary>
    /// Ends the turn of a request, so that the next one may start.
    /// </summary>
    internal void Leave() => this.connection.Release();

    /// <summary>
    /// Leaves the service alone for a while when the status of a response asks for it.
    /// </summary>
    /// <param name="statusCode">The status of the response.</param>
    /// <param name="retryAfter">When the service wants to be asked again, or null when it did not say so.</param>
    /// <returns>When the pause ends, or null when the status asks for none.</returns>
    internal DateTimeOffset? PauseAfter(HttpStatusCode statusCode, RetryConditionHeaderValue? retryAfter)
    {
        var requestedPause = this.GetRequestedPause(retryAfter);
        return statusCode switch
        {
            HttpStatusCode.Forbidden => this.Pause(requestedPause > PAUSE_AFTER_FORBIDDEN ? requestedPause.Value : PAUSE_AFTER_FORBIDDEN, ServiceRequestRefusal.SERVICE_REFUSED_ACCESS),
            HttpStatusCode.TooManyRequests or HttpStatusCode.ServiceUnavailable => this.Pause(requestedPause ?? DEFAULT_PAUSE, ServiceRequestRefusal.SERVICE_ASKED_TO_WAIT),

            _ => null,
        };
    }

    /// <summary>
    /// Waits for the interval and for the end of a short pause, and reserves the start afterward.
    /// </summary>
    /// <remarks>
    /// Only the request whose turn it is gets here. The request before it may have brought a pause meanwhile, so whoever
    /// waited in line hears of a long one at once instead of waiting in vain.
    /// </remarks>
    private async Task WaitForStartAsync(TimeSpan waitUntil, Action? reportWaiting, CancellationToken token)
    {
        while (true)
        {
            token.ThrowIfCancellationRequested();
            this.RefuseWhenPausedUntil(waitUntil);

            TimeSpan delay;
            lock (this.stateLock)
            {
                var now = this.Now;
                var start = this.nextStart > this.pausedUntil ? this.nextStart : this.pausedUntil;
                if (start <= now)
                {
                    this.nextStart = now + interval;
                    return;
                }

                delay = start - now;
            }

            reportWaiting?.Invoke();
            reportWaiting = null;

            // Timers count whole milliseconds, so a fraction is rounded up instead of asking again and again:
            await Task.Delay(TimeSpan.FromMilliseconds(Math.Ceiling(delay.TotalMilliseconds)), timeProvider, token);
        }
    }

    private void RefuseWhenPausedUntil(TimeSpan waitUntil)
    {
        lock (this.stateLock)
        {
            if (this.pausedUntil >= waitUntil)
                throw new ServiceRequestRefusedException(this.pauseReason, this.GetEndOfPause());
        }
    }

    /// <summary>
    /// Leaves the service alone for a while, unless it is left alone for longer already.
    /// </summary>
    /// <returns>When the pause ends.</returns>
    private DateTimeOffset Pause(TimeSpan pause, ServiceRequestRefusal reason)
    {
        lock (this.stateLock)
        {
            var until = this.Now + pause;
            if (until > this.pausedUntil)
            {
                this.pausedUntil = until;
                this.pauseReason = reason;
            }

            return this.GetEndOfPause();
        }
    }

    /// <summary>
    /// When the pause ends, on the clock of the user. Call it only while holding the lock.
    /// </summary>
    private DateTimeOffset GetEndOfPause() => timeProvider.GetUtcNow() + (this.pausedUntil - this.Now);

    /// <summary>
    /// How long the service asks to be left alone, or null when it names no time ahead.
    /// </summary>
    private TimeSpan? GetRequestedPause(RetryConditionHeaderValue? retryAfter)
    {
        var pause = retryAfter?.Delta ?? retryAfter?.Date - timeProvider.GetUtcNow();
        if (pause is null || pause <= TimeSpan.Zero)
            return null;

        return pause < MAX_PAUSE ? pause : MAX_PAUSE;
    }
}