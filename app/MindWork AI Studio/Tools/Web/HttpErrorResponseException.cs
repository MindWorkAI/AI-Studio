using System.Net;
using System.Net.Http.Headers;

namespace AIStudio.Tools.Web;

/// <summary>
/// A server answered with an HTTP error, and may have said when to ask again, see HTMLParser.
/// </summary>
/// <remarks>
/// An HttpRequestException knows the status code, but no header of the response.
/// </remarks>
/// <param name="message">What went wrong, with the status code and the address.</param>
/// <param name="statusCode">The status code the server answered with.</param>
/// <param name="retryAfter">When the server wants to be asked again, or null when it did not say so.</param>
public sealed class HttpErrorResponseException(string message, HttpStatusCode statusCode, RetryConditionHeaderValue? retryAfter) : HttpRequestException(message, null, statusCode)
{
    /// <summary>
    /// When the server wants to be asked again, or null when it did not say so.
    /// </summary>
    public RetryConditionHeaderValue? RetryAfter { get; } = retryAfter;
}