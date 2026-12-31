using System.Net;

using AIStudio.Tools.Web;

namespace AIStudio.Tools.ToolCallingSystem.ToolCallingImplementations.ScientificLiterature.Arxiv;

/// <summary>
/// Loads the full texts of papers from arXiv.
/// </summary>
/// <remarks>
/// The HTML version comes first: its formulas are LaTeX, its sections have headings, and it takes no reader for documents.
/// Papers from before December 2023 often have none, and neither has a paper whose sources arXiv cannot convert, so the PDF
/// file is the way out. Whoever names the PDF file gets that first, since only it has the pages.
/// </remarks>
/// <param name="retrieveAsync">Loads an address, see WebPageRetrievalService.RetrieveAsync.</param>
/// <param name="gate">Keeps the requests within the limits of arXiv.</param>
/// <param name="logger">The logger.</param>
internal sealed class ArxivFullTextClient(Func<Uri, WebPageRetrievalOptions, CancellationToken, Task<RetrievedWebPage>> retrieveAsync, ServiceRequestGate gate, ILogger logger)
{
    /// <summary>
    /// How many characters the HTML version has at least. One with less holds an error of the conversion rather than a paper.
    /// </summary>
    internal const int LEAST_CHARACTERS = 2_000;

    /// <summary>
    /// The host which holds the full texts. It is not the one of the API, so a network may block only one of them.
    /// </summary>
    internal const string SERVER = "arxiv.org";

    /// <summary>
    /// What a test asks for: the HTML version of a paper which has one, see TestAsync.
    /// </summary>
    private const string TEST_ADDRESS = $"https://{SERVER}/html/2305.06983v2";

    private const int TIMEOUT_SECONDS = 60;

    /// <summary>
    /// Loads the full text of a paper.
    /// </summary>
    /// <param name="id">The ID of the paper with its version.</param>
    /// <param name="wantsPdfFile">Whether the PDF file comes first.</param>
    /// <param name="documents">Whether PDF files may be loaded, and how large they may be.</param>
    /// <param name="reportWaiting">Called when a request has to wait for its turn.</param>
    /// <param name="token">The cancellation token.</param>
    /// <returns>The file with the text, or why there is none.</returns>
    /// <exception cref="ScholarlyDatabaseException">arXiv did not answer, or not in a way which helps.</exception>
    public async Task<PaperFullText> LoadAsync(ArxivId id, bool wantsPdfFile, WebDocumentSettings documents, Action reportWaiting, CancellationToken token)
    {
        if (!wantsPdfFile)
            return await this.LoadHtmlVersionAsync(id, reportWaiting, token) ?? await this.LoadPdfFileAsync(id, documents, reportWaiting, token);

        var pdfFile = await this.LoadPdfFileAsync(id, documents, reportWaiting, token);
        return pdfFile.FilePath is null && await this.LoadHtmlVersionAsync(id, reportWaiting, token) is { } htmlVersion ? htmlVersion : pdfFile;
    }

    /// <summary>
    /// Finds out whether the server of the full texts answers.
    /// </summary>
    /// <remarks>
    /// Asks for the headers of a paper only, which arXiv answers without sending the paper. The request takes the same way
    /// as that for a whole paper: it goes around the proxy of the system, for instance, which those to the API do not. The
    /// PDF files are on the same server, so nothing else has to be asked, whatever the settings say about documents.
    /// </remarks>
    /// <param name="timeout">How long arXiv may take for the answer.</param>
    /// <param name="reportWaiting">Called when the request has to wait for its turn.</param>
    /// <param name="token">The cancellation token.</param>
    /// <exception cref="ScholarlyDatabaseException">arXiv did not answer, or not as expected.</exception>
    public async Task TestAsync(TimeSpan timeout, Action reportWaiting, CancellationToken token)
    {
        try
        {
            await this.RetrieveAsync(new Uri(TEST_ADDRESS), new() { TimeoutSeconds = (int)timeout.TotalSeconds, IsTargetAllowed = IsAtArxiv, OnlySource = true, OnlyHeaders = true }, reportWaiting, token);
        }
        catch (Exception exception) when (exception is WebPageHttpErrorException or WebPageUnsupportedContentTypeException)
        {
            throw new ScholarlyDatabaseException(ScholarlyDatabaseFailure.ERROR, ArxivDatabase.NAME, innerException: exception);
        }
    }

    /// <summary>
    /// Loads the HTML version into a file, or returns null when the paper has none which AI Studio can read.
    /// </summary>
    private async Task<PaperFullText?> LoadHtmlVersionAsync(ArxivId id, Action reportWaiting, CancellationToken token) => await this.LoadHtmlAsync(new Uri(id.HtmlAddress), reportWaiting, token) is { } paper
        ? PaperFullText.Of(await WriteAsync(paper.Markdown, token), PaperLibrary.MARKDOWN_EXTENSION, paper.License)
        : null;

    /// <summary>
    /// Loads the PDF file, unless the settings allow no documents.
    /// </summary>
    private async Task<PaperFullText> LoadPdfFileAsync(ArxivId id, WebDocumentSettings documents, Action reportWaiting, CancellationToken token) => documents.Access is DocumentAccess.OFF
        ? PaperFullText.Missing(FullTextMissingReason.DOCUMENTS_SWITCHED_OFF)
        : await this.LoadPdfAsync(new Uri(id.PdfAddress), documents.MaxBytes, reportWaiting, token);

    /// <summary>
    /// Loads the HTML version, or returns null when the paper has none which AI Studio can read.
    /// </summary>
    private async Task<ArxivHtmlPaper?> LoadHtmlAsync(Uri address, Action reportWaiting, CancellationToken token)
    {
        RetrievedWebPage page;
        try
        {
            page = await this.RetrieveAsync(address, new() { TimeoutSeconds = TIMEOUT_SECONDS, IsTargetAllowed = IsAtArxiv, OnlySource = true }, reportWaiting, token);
        }
        catch (WebPageHttpErrorException exception) when (IsNotThere(exception.StatusCode))
        {
            return null;
        }
        catch (WebPageUnreachableException exception) when (exception.IsTooLarge)
        {
            logger.LogInformation("The HTML version of a paper is too large to read, so its PDF file has to do.");
            return null;
        }
        catch (WebPageUnsupportedContentTypeException)
        {
            return null;
        }

        try
        {
            var paper = ArxivHtmlPaper.Read(page.Page.Body, page.Page.FinalUrl);
            return paper.Markdown.Length < LEAST_CHARACTERS ? null : paper;
        }
        catch (InvalidOperationException exception)
        {
            logger.LogWarning(exception, "The HTML version of a paper cannot be converted, so its PDF file has to do.");
            return null;
        }
    }

    private async Task<PaperFullText> LoadPdfAsync(Uri address, long maxBytes, Action reportWaiting, CancellationToken token)
    {
        try
        {
            // The runtime reads the file later, part by part, so nothing of it is read here:
            var page = await this.RetrieveAsync(address, new()
            {
                TimeoutSeconds = TIMEOUT_SECONDS,
                IsTargetAllowed = IsAtArxiv,
                OnlySource = true,
                Documents = new() { IsAllowed = (_, _) => true, MaxBytes = maxBytes, MaxCharacters = 0, OnlyDownload = true, WaitWhileDataArrives = true },
            }, reportWaiting, token);

            return page.DocumentPath is { } filePath
                ? PaperFullText.Of(filePath, PaperLibrary.PDF_EXTENSION, null)
                : PaperFullText.Missing(FullTextMissingReason.NOT_OFFERED);
        }
        catch (WebPageHttpErrorException exception) when (IsNotThere(exception.StatusCode))
        {
            return PaperFullText.Missing(FullTextMissingReason.NOT_OFFERED);
        }
        catch (WebDocumentUnreadableException)
        {
            // The only reason while nothing is read:
            return PaperFullText.Missing(FullTextMissingReason.TOO_LARGE);
        }
    }

    /// <summary>
    /// Loads an address within the limits of arXiv.
    /// </summary>
    /// <exception cref="ScholarlyDatabaseException">arXiv did not answer, or refused to.</exception>
    /// <exception cref="WebPageHttpErrorException">arXiv has nothing at this address.</exception>
    /// <exception cref="WebPageUnreachableException">The page is too large.</exception>
    private async Task<RetrievedWebPage> RetrieveAsync(Uri address, WebPageRetrievalOptions options, Action reportWaiting, CancellationToken token)
    {
        try
        {
            using var turn = await gate.EnterAsync(reportWaiting, token);
            try
            {
                return await retrieveAsync(address, options, token);
            }
            catch (WebPageHttpErrorException exception) when (!IsNotThere(exception.StatusCode))
            {
                var availableAt = turn.ReportStatus(exception.StatusCode, exception.RetryAfter);
                logger.LogWarning("arXiv answered the request for the full text of a paper with an error. StatusCode={StatusCode}", (int)exception.StatusCode);
                throw ScholarlyDatabaseException.Of(exception.StatusCode, ArxivDatabase.NAME, availableAt);
            }
        }
        catch (ServiceRequestRefusedException refusal)
        {
            throw ScholarlyDatabaseException.Of(refusal, ArxivDatabase.NAME);
        }
        catch (WebPageTimeoutException exception)
        {
            throw new ScholarlyDatabaseException(ScholarlyDatabaseFailure.TIMED_OUT, ArxivDatabase.NAME, innerException: exception);
        }
        catch (WebPageUnreachableException exception) when (!exception.IsTooLarge)
        {
            throw new ScholarlyDatabaseException(ScholarlyDatabaseFailure.UNREACHABLE, ArxivDatabase.NAME, innerException: exception);
        }
        catch (WebPageAccessBlockedException exception)
        {
            throw new ScholarlyDatabaseException(ScholarlyDatabaseFailure.ERROR, ArxivDatabase.NAME, innerException: exception);
        }
    }

    private static async Task<string> WriteAsync(string markdown, CancellationToken token)
    {
        var filePath = TemporaryFiles.GetFilePath(PaperLibrary.MARKDOWN_EXTENSION);
        try
        {
            await File.WriteAllTextAsync(filePath, markdown, token);
            return filePath;
        }
        catch
        {
            File.Delete(filePath);
            throw;
        }
    }

    private static bool IsNotThere(HttpStatusCode statusCode) => statusCode is HttpStatusCode.NotFound or HttpStatusCode.Gone;

    // A redirect must not lead a request elsewhere:
    private static bool IsAtArxiv(Uri address) => address.Scheme == Uri.UriSchemeHttps && address.Host is SERVER or $"www.{SERVER}";
}