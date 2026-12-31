using System.Net;
using System.Net.Http.Headers;

namespace AIStudio.Tools.Web;

/// <summary>
/// A web page answered with an HTTP error, such as 404 for a page which is gone, see WebPageRetrievalService.
/// </summary>
/// <remarks>
/// It derives from InvalidOperationException, so code which handles every page that failed alike keeps doing so.
/// Code which logs tells it apart: an answer like this is the doing of the server and happens all the time on the
/// web, e.g., when a search service lists a page which no longer exists. It is logged as a warning without a stack
/// trace, which would say nothing but where AI Studio read the answer.
/// </remarks>
/// <param name="message">What went wrong, with the status code and the address.</param>
/// <param name="statusCode">The status code the server answered with.</param>
/// <param name="innerException">The exception of the request.</param>
/// <param name="retryAfter">When the server wants to be asked again, or null when it did not say so.</param>
public sealed class WebPageHttpErrorException(string message, HttpStatusCode statusCode, Exception innerException, RetryConditionHeaderValue? retryAfter = null) : InvalidOperationException(message, innerException)
{
    /// <summary>
    /// The status code the server answered with.
    /// </summary>
    public HttpStatusCode StatusCode { get; } = statusCode;

    /// <summary>
    /// When the server wants to be asked again, or null when it did not say so.
    /// </summary>
    public RetryConditionHeaderValue? RetryAfter { get; } = retryAfter;
}