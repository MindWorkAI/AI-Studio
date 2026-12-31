using System.Net;
using System.Net.Sockets;
using AIStudio.Provider;
using HtmlAgilityPack;

namespace AIStudio.Tools.Web;

/// <summary>
/// Reads web pages, text documents, and, where the caller allows it, documents such as PDFs.
/// </summary>
/// <param name="htmlParser">Performs the requests.</param>
/// <param name="documentReader">Reads documents through the runtime, or null where no document is ever read.</param>
public sealed class WebPageRetrievalService(HTMLParser htmlParser, WebDocumentReader? documentReader = null)
{
    private const int MAX_RESPONSE_BYTES = 5 * 1024 * 1024; // 5MB

    /// <summary>
    /// Reads the page or document at an address.
    /// </summary>
    /// <remarks>
    /// A document is read only when the options allow documents for the address which returned
    /// it, see WebDocumentOptions. It streams into a file of its own, which the runtime reads and
    /// which is deleted right after, whether reading succeeded, failed, or was cancelled. Reading
    /// its text has the timeout of the options, as the download has, see WebDocumentOptions.WaitWhileDataArrives. Whether a response counts as
    /// a document is decided by its media type, or by the file name of its address when it has
    /// none, as everything else is read as HTML or text; what kind of document it is, the runtime
    /// decides by its content.<br/><br/>
    /// A caller which asks to keep the file, see WebDocumentOptions.KeepFile, gets it with the
    /// document and deletes it itself. Only a document which was read is handed over: a failed or
    /// cancelled retrieval deletes its file here. With WebDocumentOptions.OnlyDownload, the document is
    /// handed over right after its download, and nobody read it yet.
    /// </remarks>
    public async Task<RetrievedWebPage> RetrieveAsync(
        Uri url,
        WebPageRetrievalOptions options,
        CancellationToken token = default)
    {
        string? documentPath = null;
        RetrievedWebPage? retrievedPage = null;
        try
        {
            retrievedPage = await this.RetrieveCoreAsync(url, options, path => documentPath = path, token);
            return retrievedPage;
        }
        finally
        {
            if (documentPath is not null && retrievedPage?.DocumentPath != documentPath)
                documentReader?.Delete(documentPath);
        }
    }

    private async Task<RetrievedWebPage> RetrieveCoreAsync(Uri url, WebPageRetrievalOptions options, Action<string> rememberDocumentPath, CancellationToken token)
    {
        var triedOsSso = false;
        var requiredProviderConfidence = ConfidenceLevel.NONE;
        var lastAddressIsNonPublic = false;

        // Always overwritten: the media type is validated before the body is read, so no page
        // arrives without the check having decided what it is.
        var contentKind = WebContentKind.HTML_PAGE;
        var documentDownload = options.Documents is { } documents && documentReader is not null
            ? new HTMLParserDocumentDownload((mediaType, finalUrl) =>
            {
                // Pages and text formats are read as before, wherever they come from, and images,
                // audio, or video are refused by the media type check before their body is downloaded:
                if (!WebContentTypeClassifier.IsDocumentCandidate(mediaType, finalUrl))
                    return null;

                // The text names no address, so a caller may hand it on without repeating one:
                if (!documents.IsAllowed(finalUrl, lastAddressIsNonPublic))
                    throw new WebPageAccessBlockedException("The address returned a document, such as a PDF, which may not be read from there.", WebPageAccessBlockReason.DOCUMENT_NOT_ALLOWED);

                var path = documentReader.CreatePath();
                rememberDocumentPath(path);
                return path;
            }, documents.MaxBytes, documents.WaitWhileDataArrives ? TimeSpan.FromSeconds(options.TimeoutSeconds) : null)
            : null;

        HTMLParserWebPage page;
        try
        {
            page = await htmlParser.LoadWebPageAsync(
                url,
                options.TimeoutSeconds,
                async (candidateUrl, validationToken) =>
                {
                    var addresses = await WebTargetGuard.ResolveValidatedUrlAddressesAsync(candidateUrl, options, validationToken);
                    // Overwritten with every request, so it holds what the last one reached, the
                    // one which returned the page:
                    lastAddressIsNonPublic = addresses.Any(WebTargetGuard.IsNonPublicAddress);
                    if (lastAddressIsNonPublic)
                        requiredProviderConfidence = ConfidenceLevel.HIGH;

                    return addresses;
                },
                MAX_RESPONSE_BYTES,
                options.UseOsSso ? ExternalWebAuthenticationMode.OS_DEFAULT_CREDENTIALS : ExternalWebAuthenticationMode.NONE,
                shouldUseDefaultCredentials: (candidateUrl, addresses) =>
                {
                    var shouldTryOsSso = ShouldTryOsSso(url, candidateUrl, addresses, options);
                    triedOsSso |= shouldTryOsSso;
                    return shouldTryOsSso;
                },
                validateMediaType: mediaType => contentKind = WebContentTypeClassifier.Classify(mediaType) ??
                    throw new WebPageUnsupportedContentTypeException($"Unsupported content type '{mediaType}'. Only HTML pages and text formats such as plain text, JSON, XML, or CSV are supported."),
                documentDownload: documentDownload,
                onlyHeaders: options.OnlyHeaders,
                token: token);
        }
        catch (OperationCanceledException) when (!token.IsCancellationRequested)
        {
            throw new WebPageTimeoutException($"Loading the web page timed out after {options.TimeoutSeconds} seconds.");
        }
        catch (HttpRequestException exception)
        {
            if (FindBlockedException(exception) is { } blockedException)
                throw blockedException;

            if (triedOsSso && exception.StatusCode is HttpStatusCode.Unauthorized)
            {
                throw new WebPageHttpErrorException(
                    $"Loading the web page failed: The server returned HTTP 401 (Unauthorized) for '{url}'. The host is reachable and AI Studio already tried your operating system's default sign-in, but the server did not accept it or requires an additional browser session/cookies.",
                    HttpStatusCode.Unauthorized,
                    exception);
            }

            // The server answered, but not with the page, e.g., because it is gone:
            if (exception.StatusCode is { } statusCode)
                throw new WebPageHttpErrorException($"Loading the web page failed: {exception.Message}", statusCode, exception, (exception as HttpErrorResponseException)?.RetryAfter);

            // The server could not be reached, or it closed the connection before it answered:
            throw new WebPageUnreachableException($"Loading the web page failed: {exception.Message}", exception);
        }

        // The server broke the connection off while it sent the page or document. An IOException of the disk, while
        // a document is written to its file, has no socket below it and stays what it is:
        catch (IOException exception) when (exception is HttpIOException || exception.InnerException is SocketException)
        {
            throw new WebPageUnreachableException($"Loading the web page failed: {exception.Message}", exception);
        }

        if (page.DocumentPath is { } downloadedPath && documentReader is not null && options.Documents is not null)
        {
            return options.Documents.OnlyDownload
                ? HandOverDocument(page, downloadedPath, requiredProviderConfidence, lastAddressIsNonPublic)
                : await ReadDocumentAsync(documentReader, page, downloadedPath, options.Documents, options.TimeoutSeconds, requiredProviderConfidence, lastAddressIsNonPublic, token);
        }

        return new RetrievedWebPage
        {
            Page = page,
            ContentKind = contentKind,
            ExtractedPage = contentKind switch
            {
                _ when options.OnlySource => DescribeDocument(page, string.Empty),
                WebContentKind.TEXT_DOCUMENT => WebTextContentExtractor.Extract(page.Body, page.ContentType, page.FinalUrl),
                _ => WebPageContentExtractor.Extract(ParseHtml(page.Body), page.FinalUrl),
            },
            RetrievedAtUtc = DateTimeOffset.UtcNow,
            RequiredProviderConfidence = requiredProviderConfidence,
            ReachedNonPublicAddress = lastAddressIsNonPublic,
        };
    }

    private static async Task<RetrievedWebPage> ReadDocumentAsync(WebDocumentReader reader, HTMLParserWebPage page, string path, WebDocumentOptions documents, int timeoutSeconds, ConfidenceLevel requiredProviderConfidence, bool reachedNonPublicAddress, CancellationToken token)
    {
        //
        // The runtime would take up to its own extraction timeout of several minutes, which would
        // hold up the chat far beyond the timeout its user set for the tool:
        //
        using var timeoutCts = CancellationTokenSource.CreateLinkedTokenSource(token);
        timeoutCts.CancelAfter(TimeSpan.FromSeconds(timeoutSeconds));
        var extraction = await reader.ReadAsync(path, page.FinalUrl, documents.MaxCharacters, documents.ReportingScope, timeoutCts.Token);
        if (!extraction.HasUsableContent)
        {
            token.ThrowIfCancellationRequested();
            if (timeoutCts.IsCancellationRequested)
                throw new WebPageTimeoutException($"Reading the text of the document timed out after {timeoutSeconds} seconds.");

            // A document AI Studio cannot read is an expected outcome; a failure of the runtime or the disk is none:
            var failure = WebDocumentReader.DescribeFailure(extraction);
            throw WebDocumentReader.IsFailureOfTheDocument(extraction.ErrorCode) ? new WebDocumentUnreadableException(failure) : new InvalidOperationException(failure);
        }

        return new RetrievedWebPage
        {
            Page = page,
            ContentKind = WebContentKind.DOCUMENT,
            ExtractedPage = DescribeDocument(page, extraction.Content.Replace("\r\n", "\n", StringComparison.Ordinal).Trim()),
            RetrievedAtUtc = DateTimeOffset.UtcNow,
            RequiredProviderConfidence = requiredProviderConfidence,
            ReachedNonPublicAddress = reachedNonPublicAddress,
            IsCutAtCharacterLimit = extraction.IsShortened,
            HasUnreadableParts = extraction.Outcome is FileExtractionOutcome.PARTIAL,
            DocumentPath = documents.KeepFile ? path : null,
        };
    }

    /// <summary>
    /// Hands a downloaded document over without reading it.
    /// </summary>
    private static RetrievedWebPage HandOverDocument(HTMLParserWebPage page, string path, ConfidenceLevel requiredProviderConfidence, bool reachedNonPublicAddress) => new()
    {
        Page = page,
        ContentKind = WebContentKind.DOCUMENT,
        ExtractedPage = DescribeDocument(page, string.Empty),
        RetrievedAtUtc = DateTimeOffset.UtcNow,
        RequiredProviderConfidence = requiredProviderConfidence,
        ReachedNonPublicAddress = reachedNonPublicAddress,
        DocumentPath = path,
    };

    /// <summary>
    /// What is known of a document: the name of its file and, once it was read, its text. The same goes for a page whose
    /// content the caller reads itself, see WebPageRetrievalOptions.OnlySource.
    /// </summary>
    private static ExtractedWebPage DescribeDocument(HTMLParserWebPage page, string text) => new()
    {
        Title = page.FileName ?? GetFileName(page.FinalUrl),
        Description = string.Empty,
        Authors = [],
        PublishedTime = string.Empty,
        ModifiedTime = string.Empty,
        Language = string.Empty,
        SiteName = string.Empty,
        CanonicalUrl = null,
        Markdown = text,
        Outline = [],
    };

    private static string GetFileName(Uri url)
    {
        var fileName = Path.GetFileName(Uri.UnescapeDataString(url.AbsolutePath));
        return string.IsNullOrWhiteSpace(fileName) ? url.Host : fileName;
    }

    private static HtmlDocument ParseHtml(string html)
    {
        var document = new HtmlDocument();
        document.LoadHtml(html);
        return document;
    }

    private static WebPageAccessBlockedException? FindBlockedException(Exception exception)
    {
        if (exception is WebPageAccessBlockedException blockedException)
            return blockedException;

        if (exception is AggregateException aggregateException)
        {
            foreach (var innerException in aggregateException.InnerExceptions)
            {
                if (FindBlockedException(innerException) is { } innerBlockedException)
                    return innerBlockedException;
            }
        }

        return exception.InnerException is null ? null : FindBlockedException(exception.InnerException);
    }

    private static bool ShouldTryOsSso(
        Uri originalUrl,
        Uri candidateUrl,
        IReadOnlyList<IPAddress> addresses,
        WebPageRetrievalOptions options) =>
        options is { UseOsSso: true, ProviderConfidence: >= ConfidenceLevel.HIGH } &&
        candidateUrl.Scheme.Equals(Uri.UriSchemeHttps, StringComparison.OrdinalIgnoreCase) &&
        originalUrl.Scheme.Equals(candidateUrl.Scheme, StringComparison.OrdinalIgnoreCase) &&
        originalUrl.Host.Equals(candidateUrl.Host, StringComparison.OrdinalIgnoreCase) &&
        originalUrl.Port == candidateUrl.Port &&
        !WebTargetGuard.IsBlockedHostName(candidateUrl.Host) &&
        options.IsPrivateHostAllowed?.Invoke(candidateUrl.Host) is true &&
        addresses.Count > 0 &&
        addresses.All(WebTargetGuard.IsNonPublicAddress);
}