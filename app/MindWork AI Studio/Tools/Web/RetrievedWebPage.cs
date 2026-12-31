using AIStudio.Provider;

namespace AIStudio.Tools.Web;

/// <summary>
/// A web page or text document as the retrieval service read it.
/// </summary>
/// <remarks>
/// Nothing here is filtered for prompt injections yet. Everything a caller hands on to a model
/// has to go through the WebPageContentSanitizer or the PromptInjectionGuardService first, after
/// it was cut down to what the model actually gets: only that part needs checking, and a page
/// can be far larger.
/// </remarks>
public sealed class RetrievedWebPage
{
    public required HTMLParserWebPage Page { get; init; }

    /// <summary>
    /// Whether the content was extracted from an HTML page or is the text of a document.
    /// </summary>
    public required WebContentKind ContentKind { get; init; }

    public required ExtractedWebPage ExtractedPage { get; init; }

    public required DateTimeOffset RetrievedAtUtc { get; init; }

    public ConfidenceLevel RequiredProviderConfidence { get; init; } = ConfidenceLevel.NONE;

    /// <summary>
    /// Whether the page was read from a non-public address, such as one in the intranet or behind
    /// a VPN.
    /// </summary>
    /// <remarks>
    /// Only the request which returned the page counts, the last one after every redirect: it is
    /// where the content came from. A public address which redirects into the intranet therefore
    /// counts, and an intranet address which redirects to a public page, such as a sign-in page,
    /// does not.<br/><br/>
    /// The content of such a page is internal, so a caller which hands it to a model has to keep
    /// it from leaving the organization. Stated here rather than read from
    /// RequiredProviderConfidence, which answers another question: it counts every request, so the
    /// address of an intranet page does not reach a less trusted provider either.
    /// </remarks>
    public bool ReachedNonPublicAddress { get; init; }

    /// <summary>
    /// For a document: whether its text ends at the character limit of WebDocumentOptions while the
    /// document goes on.
    /// </summary>
    public bool IsCutAtCharacterLimit { get; init; }

    /// <summary>
    /// For a document: whether parts of it, such as single pages, could not be read.
    /// </summary>
    public bool HasUnreadableParts { get; init; }

    /// <summary>
    /// For a document whose file the caller asked to keep, see WebDocumentOptions.KeepFile and OnlyDownload: the file it
    /// was downloaded to, in the temporary folder of AI Studio and without an extension. Null otherwise.
    /// </summary>
    /// <remarks>
    /// The caller owns the file and has to delete it once it does not keep it.
    /// </remarks>
    public string? DocumentPath { get; init; }
}