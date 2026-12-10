namespace AIStudio.Tools.Web;

/// <summary>
/// Loading a web page, or reading the text of a document it returned, took longer than the timeout of the
/// retrieval, see WebPageRetrievalService.
/// </summary>
/// <remarks>
/// A slow server or a large document is what reading the web brings along, not something going wrong in AI Studio.
/// It is therefore logged as a warning without a stack trace, which would say nothing but where AI Studio waited.
/// It derives from TimeoutException, so code which handles every timeout alike, such as the searches which read
/// several pages, keeps doing so. The message names no address, because it reaches the model.
/// </remarks>
/// <param name="message">What took too long, with the timeout.</param>
public sealed class WebPageTimeoutException(string message) : TimeoutException(message);