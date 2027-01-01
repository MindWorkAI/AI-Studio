using System.Net;

namespace AIStudio.Provider;

/// <summary>
/// Decides whether a request a provider could not answer goes out again, and after how long.
/// </summary>
/// <remarks>
/// A provider which is overloaded usually recovers within seconds or a few minutes, and all of them ask their clients to
/// try again later. So AI Studio waits longer from attempt to attempt, about six minutes in total. All attempts share the
/// time limit of the request: a wait which does not fit into the rest of it would end in a timeout, which says nothing
/// about the actual problem, so AI Studio gives up right away instead.<br/><br/>
/// A provider may name the time to wait itself. AI Studio never asks earlier than that. Some name one second each time
/// whatever happens, which would use up all attempts within moments. Therefore, only the first wait follows
/// such a short time; every further one lasts at least as long as the step before it in the plan of AI Studio.
/// </remarks>
internal static class ProviderRetryPolicy
{
    /// <summary>
    /// How often a request goes out at most, the first attempt included.
    /// </summary>
    public const int MAX_ATTEMPTS = 6;

    /// <summary>
    /// The longest time AI Studio waits because a provider asks for it. Whoever needs longer has reached a limit rather than a short bottleneck.
    /// </summary>
    internal static readonly TimeSpan MAX_REQUESTED_WAIT = TimeSpan.FromMinutes(2);

    /// <summary>
    /// How much longer a wait may become by chance, so that many computers do not come back at the same moment.
    /// </summary>
    internal const double MAX_JITTER = 0.25;

    /// <summary>
    /// The waits after the first, second, and every further attempt; there is none after the last one.
    /// </summary>
    internal static readonly IReadOnlyList<TimeSpan> DELAYS =
    [
        TimeSpan.FromSeconds(16),
        TimeSpan.FromSeconds(64),
        TimeSpan.FromSeconds(90),
        TimeSpan.FromSeconds(90),
        TimeSpan.FromSeconds(90),
    ];

    /// <summary>
    /// Decides what happens after a failed attempt.
    /// </summary>
    /// <param name="statusCode">The status the provider answered with.</param>
    /// <param name="refusesRetry">Whether the provider said that another attempt is pointless.</param>
    /// <param name="requestedWait">How long the provider asks to wait; null when it did not say so.</param>
    /// <param name="failedAttempts">How many attempts failed so far, this one included.</param>
    /// <param name="remainingTime">What is left of the time limit of the request.</param>
    /// <param name="random">A random value from 0 up to 1, which makes the wait longer.</param>
    /// <returns>How long to wait, or that AI Studio gives up.</returns>
    public static ProviderRetryDecision Decide(HttpStatusCode statusCode, bool refusesRetry, TimeSpan? requestedWait, int failedAttempts, TimeSpan remainingTime, double random)
    {
        if (refusesRetry || !IsTemporary(statusCode))
            return ProviderRetryDecision.GIVE_UP;

        // Comes before the number of attempts, because the time the provider named helps the user in any case:
        if (requestedWait > MAX_REQUESTED_WAIT || requestedWait >= remainingTime)
            return new(null, requestedWait);

        if (failedAttempts >= MAX_ATTEMPTS)
            return ProviderRetryDecision.GIVE_UP;

        var wait = DELAYS[failedAttempts - 1];
        if (requestedWait is { } requested)
        {
            var leastWait = failedAttempts is 1 ? TimeSpan.Zero : DELAYS[failedAttempts - 2];
            wait = requested > leastWait ? requested : leastWait;
        }

        wait += wait * MAX_JITTER * random;
        return wait < remainingTime ? new(wait) : ProviderRetryDecision.GIVE_UP;
    }

    /// <summary>
    /// Whether the same request may succeed later. A server which answers 501 cannot do what we ask for at all.
    /// </summary>
    private static bool IsTemporary(HttpStatusCode statusCode) => statusCode switch
    {
        HttpStatusCode.RequestTimeout or HttpStatusCode.TooManyRequests => true,
        HttpStatusCode.NotImplemented => false,

        _ => statusCode >= HttpStatusCode.InternalServerError,
    };
}