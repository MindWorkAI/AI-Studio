namespace AIStudio.Tools.Web;

/// <summary>
/// Why a request to a service with limits did not start, see ServiceRequestGate.
/// </summary>
public enum ServiceRequestRefusal
{
    /// <summary>
    /// Too many requests of this app waited for the service.
    /// </summary>
    TOO_MANY_REQUESTS_WAITING,

    /// <summary>
    /// The service wants fewer requests for now.
    /// </summary>
    SERVICE_ASKED_TO_WAIT,

    /// <summary>
    /// The service refused access.
    /// </summary>
    SERVICE_REFUSED_ACCESS,
}