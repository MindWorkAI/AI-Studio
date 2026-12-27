using AIStudio.Tools.PluginSystem;

namespace AIStudio.Tools.Web;

/// <summary>
/// Says why AI Studio refused to load a web page for the AI.
/// </summary>
public static class WebPageAccessBlockReasonExtensions
{
    private static string TB(string fallbackEN) => I18N.I.T(fallbackEN, typeof(WebPageAccessBlockReasonExtensions).Namespace, nameof(WebPageAccessBlockReasonExtensions));

    /// <param name="reason">Why the web page was refused.</param>
    extension(WebPageAccessBlockReason reason)
    {
        /// <summary>
        /// The reason in the language of the app. It names no address, so that nobody repeats one which the AI must not learn.
        /// </summary>
        /// <remarks>
        /// The message of the WebPageAccessBlockedException is for the log. A tool which knows more about a reason, e.g., which
        /// addresses it may reach, says so itself; the last text is for a reason which such a tool forgot.
        /// </remarks>
        public string Explanation => reason switch
        {
            WebPageAccessBlockReason.UNSUPPORTED_SCHEME => TB("The AI may load only web pages whose address begins with http:// or https://."),
            WebPageAccessBlockReason.LOCAL_HOST_NAME => TB("The address leads to this computer, where the AI may not load any web page."),
            WebPageAccessBlockReason.NEVER_ALLOWED_ADDRESS => TB("The address leads to this computer or to a part of the network which holds no web pages, so the AI may not load it."),
            WebPageAccessBlockReason.PRIVATE_HOST_NOT_ALLOWED => TB("The web page lies in a private network. The AI may load such a page only from the allowed private hosts configured in AI Studio, and this one is none of them."),
            WebPageAccessBlockReason.INSUFFICIENT_PROVIDER_CONFIDENCE => TB("The web page was not loaded because private or VPN web pages require a High-confidence provider."),
            _ => TB("AI Studio must not load this web page for the AI."),
        };
    }
}