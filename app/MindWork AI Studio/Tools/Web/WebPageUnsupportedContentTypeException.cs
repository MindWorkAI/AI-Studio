namespace AIStudio.Tools.Web;

/// <summary>
/// An address returned something which is neither a web page nor a text, such as an image, an archive, or a document
/// where none may be read, see WebPageRetrievalService.
/// </summary>
/// <remarks>
/// It derives from InvalidOperationException, so code which handles every page that failed alike keeps doing so.
/// Code which logs tells it apart: search services list documents all the time, and by default, AI Studio reads none
/// which the search found. Nothing goes wrong then, so it is logged without a stack trace.
/// </remarks>
/// <param name="message">What was returned and what is supported, as the model reads it.</param>
public sealed class WebPageUnsupportedContentTypeException(string message) : InvalidOperationException(message);