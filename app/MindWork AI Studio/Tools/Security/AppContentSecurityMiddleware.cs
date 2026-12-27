using Microsoft.Extensions.Primitives;

namespace AIStudio.Tools.Security;

/// <summary>
/// Keeps the window of the app from loading images from the internet, whatever a page contains.
/// </summary>
/// <remarks>
/// An answer may carry the address of an image into which a prompt injection wrote something out of the chat: loading the
/// image sends that text to its server without a click. AI Studio shows no image from the web in the first place, see
/// MarkdownDisplayExtension; this policy is the second line, for whatever that one misses, e.g., an address in a style.
/// Images of the app itself and embedded ones stay allowed.
///
/// The second header keeps the browser from looking up the hosts of the links it shows, since their names may carry
/// something as well.
///
/// Every policy a response states applies on its own. So this one joins those which Blazor and the endpoints set, such as
/// the stricter one of the preview of a visual briefing, instead of replacing them. It is added right before the headers
/// leave, because Blazor adds its own one as if there was no other yet.
/// </remarks>
/// <param name="next">The next middleware.</param>
public sealed class AppContentSecurityMiddleware(RequestDelegate next)
{
    /// <summary>
    /// The images the window may load: those of the app server and embedded ones.
    /// </summary>
    public const string IMAGE_POLICY = "img-src 'self' data:";

    /// <summary>
    /// The header which decides whether the browser looks up the hosts of links in advance.
    /// </summary>
    public const string DNS_PREFETCH_HEADER = "X-DNS-Prefetch-Control";

    public Task InvokeAsync(HttpContext context)
    {
        context.Response.OnStarting(AddHeaders, context.Response);
        return next(context);
    }

    private static Task AddHeaders(object response)
    {
        var headers = ((HttpResponse)response).Headers;
        headers.ContentSecurityPolicy = StringValues.Concat(headers.ContentSecurityPolicy, IMAGE_POLICY);
        headers[DNS_PREFETCH_HEADER] = "off";
        return Task.CompletedTask;
    }
}