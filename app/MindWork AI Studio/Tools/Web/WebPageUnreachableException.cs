namespace AIStudio.Tools.Web;

/// <summary>
/// A web page could not be reached: its host did not resolve, the connection failed or broke off, or the server
/// redirected without end, see WebPageRetrievalService.
/// </summary>
/// <remarks>
/// It derives from InvalidOperationException, so code which handles every page that failed alike keeps doing so.
/// Code which logs tells it apart: a server which closes the connection, often because it refuses readers without
/// a browser, or a host which no longer exists is what reading the web brings along, not something going wrong in
/// AI Studio. It is logged as a warning without a stack trace, which would say nothing but where AI Studio read;
/// the log names the Reason instead. The message stays the one the model has always read.
/// </remarks>
/// <param name="message">What went wrong, as the model reads it.</param>
/// <param name="innerException">The exception of the request or of the name resolution, or null when there is none.</param>
public sealed class WebPageUnreachableException(string message, Exception? innerException) : InvalidOperationException(message, innerException)
{
    /// <summary>
    /// The innermost cause, such as a response which ended early, for the log.
    /// </summary>
    /// <remarks>
    /// The message of the request alone often says no more than that an error occurred while sending it.
    /// </remarks>
    public string Reason => this.GetBaseException().Message;

    /// <summary>
    /// Whether the server did answer, but with more than AI Studio reads of a page, see HttpContentReader.
    /// </summary>
    public bool IsTooLarge => this.InnerException is HttpRequestException { HttpRequestError: HttpRequestError.ConfigurationLimitExceeded };
}