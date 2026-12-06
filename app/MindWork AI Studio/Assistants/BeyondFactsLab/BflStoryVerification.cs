using System.Text;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;

using AIStudio.Tools.ToolCallingSystem;
using AIStudio.Tools.Web;

namespace AIStudio.Assistants.BeyondFactsLab;

/// <summary>
/// Checks whether the BeyondFacts Lab tells the text the search for literature found as literature, with its source.
/// </summary>
/// <remarks>
/// <para>
/// A model may make up a text, an author, or an address, so the lab trusts the source only when the request itself
/// shows it: a tool returned the address, so the model did not make it up, see ChatThread.RuntimeWebAddressesFromTools,
/// and a call of Read Web Page which ran opened that page and returned text, so the agent read what it summarizes. The
/// comparison is the one of WebAddresses.CreateRequestKey. Without both, the lab writes a scene in place of the text.
/// </para>
/// <para>
/// A quotation stays only when it stands on that page word for word, apart from spaces and line breaks, and is short.
/// Otherwise, the lab leaves out only the quotation, since the summary is in the words of the model anyway.
/// </para>
/// <para>
/// The addresses the tools returned live only as long as the chat of the request, so the lab checks while it tells
/// the story and stores the result, see BflStory.Kind.
/// </para>
/// </remarks>
public static partial class BflStoryVerification
{
    /// <summary>
    /// Checks the text the search for literature found.
    /// </summary>
    /// <param name="answer">What the agent answered, see BflStoryAnswer.ReadLiterature.</param>
    /// <param name="webAddressesFromTools">The addresses the tools of the request returned, as request keys, see ChatThread.RuntimeWebAddressesFromTools.</param>
    /// <param name="invocations">The calls of tools the agent made.</param>
    /// <returns>The text as the lab tells it, without a quotation which is not on the page; null when the lab cannot check its source.</returns>
    public static BflLiteratureAnswer? Verify(BflLiteratureAnswer answer, IReadOnlySet<string> webAddressesFromTools, IEnumerable<ToolInvocationTrace> invocations)
    {
        if (answer.Author.Length is 0 or > BflStory.MAX_SOURCE_CHARACTERS || answer.Work.Length is 0 or > BflStory.MAX_SOURCE_CHARACTERS || answer.Story.Length is 0 or > BflStory.MAX_TEXT_CHARACTERS)
            return null;

        // The model did not make up the address only when a tool returned it:
        if (!WebAddresses.TryCreateRequestKey(answer.Url, out var requestKey) || !webAddressesFromTools.Contains(requestKey))
            return null;

        // The agent read the page only when a call of Read Web Page opened it and returned text:
        var pages = invocations
            .Where(invocation => invocation is { WasExecuted: true, Status: ToolInvocationTraceStatus.SUCCESS } && string.Equals(invocation.ToolId, ToolSelectionRules.READ_WEB_PAGE_TOOL_ID, StringComparison.Ordinal))
            .Where(invocation => WebAddresses.TryCreateRequestKey(invocation.Arguments.GetValueOrDefault(BflResearch.URL_ARGUMENT), out var readKey) && string.Equals(readKey, requestKey, StringComparison.Ordinal))
            .Select(PageTextOf)
            .Where(text => text.Length > 0)
            .ToList();

        if (pages.Count is 0)
            return null;

        var keepsQuote = Normalized(answer.Quote).Length is > 0 and <= BflStory.MAX_QUOTE_CHARACTERS && pages.Any(page => IsOnPage(answer.Quote, page));
        return answer with { Quote = keepsQuote ? answer.Quote : string.Empty };
    }

    /// <summary>
    /// Tells whether a quotation stands on a page word for word, apart from spaces and line breaks.
    /// </summary>
    /// <remarks>
    /// Both texts are compared in the same Unicode normalization, since the same letter may arrive as one code point or
    /// as a letter with a combining mark.
    /// </remarks>
    /// <param name="quote">The quotation.</param>
    /// <param name="pageText">The text of the page.</param>
    public static bool IsOnPage(string quote, string pageText)
    {
        var normalizedQuote = Normalized(quote);
        return normalizedQuote.Length > 0 && Normalized(pageText).Contains(normalizedQuote, StringComparison.Ordinal);
    }

    /// <summary>
    /// Gets the text of the page a call of Read Web Page returned, see ReadWebPageTool.
    /// </summary>
    /// <param name="invocation">The call.</param>
    /// <returns>The text; empty when the call returned none.</returns>
    public static string PageTextOf(ToolInvocationTrace invocation) =>
        invocation.JsonResult is JsonObject result && result["content"] is JsonObject content && content["text_content"] is JsonValue value && value.TryGetValue<string>(out var text)
            ? text
            : string.Empty;

    /// <summary>
    /// Gets a text in the normalization form C, with each run of spaces and line breaks as a single space.
    /// </summary>
    /// <param name="text">The text.</param>
    private static string Normalized(string text) => WhitespacePattern().Replace(text.Normalize(NormalizationForm.FormC), " ").Trim();

    [GeneratedRegex(@"\s+")]
    private static partial Regex WhitespacePattern();
}