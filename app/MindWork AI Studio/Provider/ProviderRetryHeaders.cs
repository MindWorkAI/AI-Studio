using System.Globalization;
using System.Net.Http.Headers;

using AIStudio.Tools.Web;

namespace AIStudio.Provider;

/// <summary>
/// Reads what a provider says about another attempt in the headers of a failed response.
/// </summary>
internal static class ProviderRetryHeaders
{
    /// <summary>
    /// The time to wait in milliseconds, which OpenAI sends next to the standard header because that one knows only whole seconds.
    /// </summary>
    private const string RETRY_AFTER_MILLISECONDS = "retry-after-ms";

    /// <summary>
    /// Whether another attempt makes sense, as OpenAI and Anthropic say it.
    /// </summary>
    private const string SHOULD_RETRY = "x-should-retry";

    /// <summary>
    /// The longest time a provider can name. A wrong date must not lead to a time no calendar knows.
    /// </summary>
    internal static readonly TimeSpan MAX_NAMED_WAIT = TimeSpan.FromDays(365);

    /// <param name="headers">The headers of the failed response.</param>
    extension(HttpResponseHeaders headers)
    {
        /// <summary>
        /// Whether the provider said that another attempt is pointless.
        /// </summary>
        public bool RefusesRetry => headers.TryGetValues(SHOULD_RETRY, out var values) && values.Any(value => string.Equals(value.Trim(), "false", StringComparison.OrdinalIgnoreCase));

        /// <summary>
        /// Reads how long the provider asks to wait.
        /// </summary>
        /// <param name="timeProvider">Tells the time, for a provider which names a date.</param>
        /// <returns>The time to wait, or null when the provider named none which lies ahead.</returns>
        public TimeSpan? GetRequestedWait(TimeProvider timeProvider)
        {
            if (headers.TryGetValues(RETRY_AFTER_MILLISECONDS, out var values)
                && double.TryParse(values.FirstOrDefault(), NumberStyles.Float, CultureInfo.InvariantCulture, out var milliseconds)
                && milliseconds > 0)
                return TimeSpan.FromMilliseconds(Math.Min(milliseconds, MAX_NAMED_WAIT.TotalMilliseconds));

            var wait = headers.RetryAfter?.GetWait(timeProvider);
            return wait > MAX_NAMED_WAIT ? MAX_NAMED_WAIT : wait;
        }
    }
}