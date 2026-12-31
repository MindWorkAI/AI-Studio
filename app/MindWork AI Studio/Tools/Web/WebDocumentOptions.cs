using AIStudio.Tools.Security;

namespace AIStudio.Tools.Web;

/// <summary>
/// How a request reads a document, such as a PDF, which an address returns instead of a page.
/// </summary>
public sealed class WebDocumentOptions
{
    /// <summary>
    /// Decides whether the document may be read. Gets the address which returned it, after every
    /// redirect, and whether that address is a non-public one, see RetrievedWebPage.ReachedNonPublicAddress.
    /// </summary>
    /// <remarks>
    /// Asked once the headers have arrived and before the body is downloaded, so a refused document
    /// costs nothing but its headers.
    /// </remarks>
    public required Func<Uri, bool, bool> IsAllowed { get; init; }

    /// <summary>
    /// The largest document which is downloaded.
    /// </summary>
    public required long MaxBytes { get; init; }

    /// <summary>
    /// How many characters of its text are kept at most, see FileExtractionResult.IsShortened. Means nothing when the
    /// document is only downloaded.
    /// </summary>
    public required int MaxCharacters { get; init; }

    /// <summary>
    /// The action the document is read for, so the user hears of what the runtime filtered out of
    /// it together with the rest of that action. Null reports it right away.
    /// </summary>
    public PromptInjectionReportingScope? ReportingScope { get; init; }

    /// <summary>
    /// Whether the file the document was downloaded to stays once its text was read, for the caller to keep.
    /// </summary>
    /// <remarks>
    /// The caller then owns the file, see RetrievedWebPage.DocumentPath, and deletes it once it does not keep it, such
    /// as when the document is too long to keep in a chat. A retrieval which fails or is cancelled deletes the file all
    /// the same. Only Read Web Page keeps documents, see ReadWebPageTool; the searches which read their hits never do.
    /// </remarks>
    public bool KeepFile { get; init; }

    /// <summary>
    /// Whether the document is only downloaded, without reading its text.
    /// </summary>
    /// <remarks>
    /// For a caller which reads the document in parts later on, see FilePartReader. It gets the file in
    /// RetrievedWebPage.DocumentPath, as with KeepFile, and an empty text. Nothing looked into the file yet, so it may
    /// hold something else than the server said, and nothing filtered it.
    /// </remarks>
    public bool OnlyDownload { get; init; }

    /// <summary>
    /// Whether the download of the document goes on beyond the timeout of the request as long as its data keeps arriving.
    /// </summary>
    /// <remarks>
    /// The timeout then covers the redirects and the headers, and after them the longest pause in the data. A document
    /// of 15 MB from a server which sends 300 KB per second takes about 50 seconds, so a timeout for the whole download
    /// fails on documents well below the size limit. Only Read Web Page waits so, see ReadWebPageTool: the searches
    /// read several hits within a time budget of their own, which one slow document must not use up.
    /// </remarks>
    public bool WaitWhileDataArrives { get; init; }
}