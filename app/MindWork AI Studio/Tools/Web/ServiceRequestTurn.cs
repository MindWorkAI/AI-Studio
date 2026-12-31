using System.Net;
using System.Net.Http.Headers;

namespace AIStudio.Tools.Web;

/// <summary>
/// The turn of one request to a service with limits, see ServiceRequestGate.
/// </summary>
/// <remarks>
/// Dispose it once the response was read as a whole, or the request failed. Only then may the next request start.
/// </remarks>
/// <param name="gate">The gate which gave the turn.</param>
public sealed class ServiceRequestTurn(ServiceRequestGate gate) : IDisposable
{
    private int isOver;

    /// <summary>
    /// Tells the gate that the service answered with an error, so that it can leave the service alone when it has to.
    /// </summary>
    /// <param name="statusCode">The status of the response.</param>
    /// <param name="retryAfter">When the service wants to be asked again, or null when it did not say so.</param>
    /// <returns>When the service may be asked again, so that the user can be told, or null when the status asks for no pause.</returns>
    public DateTimeOffset? ReportStatus(HttpStatusCode statusCode, RetryConditionHeaderValue? retryAfter) => gate.PauseAfter(statusCode, retryAfter);

    #region Implementation of IDisposable

    public void Dispose()
    {
        // A second release would let two requests run at the same time:
        if (Interlocked.Exchange(ref this.isOver, 1) is 0)
            gate.Leave();
    }

    #endregion
}