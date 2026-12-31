namespace AIStudio.Tools.Web;

/// <summary>
/// A request to a service with limits did not start, see ServiceRequestGate.
/// </summary>
/// <remarks>
/// Nothing was sent. The message is for the log only: a tool tells the user and the model in the language of the app, by
/// the reason and the time.
/// </remarks>
/// <param name="reason">Why the request did not start.</param>
/// <param name="availableAt">When the service may be asked again, or null when nobody knows.</param>
public sealed class ServiceRequestRefusedException(ServiceRequestRefusal reason, DateTimeOffset? availableAt) : InvalidOperationException($"The request did not start: {reason}.")
{
    /// <summary>
    /// Why the request did not start.
    /// </summary>
    public ServiceRequestRefusal Reason { get; } = reason;

    /// <summary>
    /// When the service may be asked again, or null when nobody knows.
    /// </summary>
    public DateTimeOffset? AvailableAt { get; } = availableAt;
}