using System.Net.Http.Headers;

namespace AIStudio.Tools.Web;

/// <summary>
/// Reads the header Retry-After, in which a server says when it wants to be asked again.
/// </summary>
internal static class RetryAfterExtensions
{
    /// <param name="retryAfter">The header.</param>
    extension(RetryConditionHeaderValue retryAfter)
    {
        /// <summary>
        /// How long the server wants to be left alone, whether it named a duration or a date.
        /// </summary>
        /// <param name="timeProvider">Tells the time, for a server which names a date.</param>
        /// <returns>The duration, without an upper limit, or null when the server names no time ahead.</returns>
        public TimeSpan? GetWait(TimeProvider timeProvider)
        {
            var wait = retryAfter.Delta ?? retryAfter.Date - timeProvider.GetUtcNow();
            return wait > TimeSpan.Zero ? wait : null;
        }
    }
}