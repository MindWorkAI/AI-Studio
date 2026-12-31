using AIStudio.Tools.PluginSystem;
using AIStudio.Tools.Web;

namespace AIStudio.Tools.ToolCallingSystem.ToolCallingImplementations.ScientificLiterature.Arxiv;

/// <summary>
/// arXiv, the open archive of papers from physics, mathematics, computer science, and related fields.
/// </summary>
/// <remarks>
/// Its terms of use, see https://info.arxiv.org/help/api/tou.html, allow one request every three seconds over a single
/// connection, for everything a user runs together. So the whole app shares this one object with its gate. They also ask for
/// the thank-you in the description, and nothing may read as if arXiv supported or recommended AI Studio.
/// </remarks>
internal sealed class ArxivDatabase : IPublicationSearch, IPaperProvider
{
    private static string TB(string fallbackEN) => I18N.I.T(fallbackEN, typeof(ArxivDatabase).Namespace, nameof(ArxivDatabase));

    private static string TA(string fallbackEN) => I18N.I.TA(fallbackEN, typeof(ArxivDatabase).Namespace, nameof(ArxivDatabase));

    /// <summary>
    /// The name of the archive, as it writes itself.
    /// </summary>
    internal const string NAME = "arXiv";

    /// <summary>
    /// The shortest time between two requests.
    /// </summary>
    private static readonly TimeSpan REQUEST_INTERVAL = TimeSpan.FromSeconds(3);

    private readonly TimeProvider timeProvider;
    private readonly ILogger<ArxivDatabase> logger;
    private readonly ArxivApiClient apiClient;
    private readonly ArxivFullTextClient fullTextClient;

    /// <summary>
    /// Creates the database of the app.
    /// </summary>
    /// <param name="retrievalService">Loads the full texts.</param>
    /// <param name="logger">The logger.</param>
    public ArxivDatabase(WebPageRetrievalService retrievalService, ILogger<ArxivDatabase> logger) : this(() => ExternalHttpClientTimeout.CreateHttpClient(ExternalHttpTrustPolicy.SYSTEM_TRUST_ONLY), retrievalService.RetrieveAsync, TimeProvider.System, logger)
    {
    }

    /// <summary>
    /// Creates a database with connections and a clock of the caller, for tests.
    /// </summary>
    internal ArxivDatabase(Func<HttpClient> createHttpClient, Func<Uri, WebPageRetrievalOptions, CancellationToken, Task<RetrievedWebPage>> retrieveAsync, TimeProvider timeProvider, ILogger<ArxivDatabase> logger)
    {
        this.timeProvider = timeProvider;
        this.logger = logger;

        // The limits count for the API and the full texts together:
        var gate = new ServiceRequestGate(REQUEST_INTERVAL, timeProvider);
        this.apiClient = new ArxivApiClient(createHttpClient, gate, timeProvider, logger);
        this.fullTextClient = new ArxivFullTextClient(retrieveAsync, gate, logger);
    }

    #region Implementation of IScholarlyBackend

    public string Name => NAME;

    public string SettingsGroup => "arxiv";

    public string GetDescription() => TA("An open archive with papers from physics, mathematics, computer science, and related fields, most of them preprints. No account is needed. arXiv receives the words of each search and the IP address of the computer, and it allows one request every three seconds. AI Studio is not affiliated with arXiv. Thank you to arXiv for use of its open access interoperability.");

    public IReadOnlyList<ToolSettingsGroupLink> GetLinks() =>
    [
        new(TB("About arXiv"), "https://info.arxiv.org/about/index.html"),
        new(TB("Terms of use"), "https://info.arxiv.org/help/api/tou.html"),
    ];

    public Task<ToolBackendTestResult> TestAsync(IReadOnlyDictionary<string, string> settingsValues, Action<ToolProgress> reportProgress, CancellationToken token) => ScholarlyBackendTest.RunAsync(NAME,
    [
        new(ToolBackendPart.SEARCH, ArxivApiClient.SERVER, requestToken => this.apiClient.TestAsync(ScholarlyBackendTest.REQUEST_TIMEOUT, () => ReportWaiting(reportProgress), requestToken)),
        new(ToolBackendPart.FULL_TEXTS, ArxivFullTextClient.SERVER, requestToken => this.fullTextClient.TestAsync(ScholarlyBackendTest.REQUEST_TIMEOUT, () => ReportWaiting(reportProgress), requestToken)),
    ], this.timeProvider, this.logger, token);

    #endregion

    #region Implementation of IPublicationSearch

    public Task<PublicationSearchResult> SearchAsync(PublicationQuery query, Action<ToolProgress> reportProgress, CancellationToken token) => this.apiClient.SearchAsync(query, () => ReportWaiting(reportProgress), token);

    #endregion

    #region Implementation of IPaperProvider

    public PaperReference? FindReference(string text) => ArxivId.TryParse(text, out var id, out var namesPdfFile) ? new(this, id.ToString(), (id with { Version = null }).ToString(), id.Version, id.AbstractAddress, id.SharedAddresses, namesPdfFile) : null;

    public string GetDocumentAddress(string id) => ReadId(id).PdfAddress;

    public Task<Publication?> FindPublicationAsync(PaperReference reference, Action<ToolProgress> reportProgress, CancellationToken token) => this.apiClient.FindPaperAsync(ReadId(reference.Id), () => ReportWaiting(reportProgress), token);

    public Task<PaperFullText> LoadFullTextAsync(Publication publication, bool wantsDocument, WebDocumentSettings documents, Action<ToolProgress> reportProgress, CancellationToken token)
    {
        reportProgress(new ToolProgress(TB("Loading the paper from arXiv")));
        return this.fullTextClient.LoadAsync(ReadId(publication.Id), wantsDocument, documents, () => ReportWaiting(reportProgress), token);
    }

    #endregion

    private static ArxivId ReadId(string text) => ArxivId.TryParse(text, out var id) ? id : throw new ArgumentException($"'{text}' is no ID of a paper at arXiv.", nameof(text));

    private static void ReportWaiting(Action<ToolProgress> reportProgress) => reportProgress(new ToolProgress(TB("Waiting, since arXiv allows only one request every three seconds")));
}