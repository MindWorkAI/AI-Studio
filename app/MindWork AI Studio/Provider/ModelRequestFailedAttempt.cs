using System.Net;

namespace AIStudio.Provider;

/// <summary>
/// An attempt of a request which the provider turned down, and after which the same request goes out again.
/// </summary>
/// <param name="StatusCode">The status the provider answered with, or null when nobody knows it.</param>
/// <param name="Duration">The time from sending the attempt until the provider had turned it down.</param>
/// <param name="Wait">How long the request waited afterward.</param>
public sealed record ModelRequestFailedAttempt(HttpStatusCode? StatusCode, TimeSpan Duration, TimeSpan Wait);