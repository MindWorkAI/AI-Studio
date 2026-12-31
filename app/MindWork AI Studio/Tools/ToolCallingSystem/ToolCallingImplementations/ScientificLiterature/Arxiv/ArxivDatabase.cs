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
internal sealed class ArxivDatabase : IPublicationSearch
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

    private readonly ArxivApiClient apiClient;

    /// <summary>
    /// Creates the database of the app.
    /// </summary>
    /// <param name="logger">The logger.</param>
    public ArxivDatabase(ILogger<ArxivDatabase> logger) : this(() => ExternalHttpClientTimeout.CreateHttpClient(ExternalHttpTrustPolicy.SYSTEM_TRUST_ONLY), TimeProvider.System, logger)
    {
    }

    /// <summary>
    /// Creates a database with a connection and a clock of the caller, for tests.
    /// </summary>
    internal ArxivDatabase(Func<HttpClient> createHttpClient, TimeProvider timeProvider, ILogger<ArxivDatabase> logger)
    {
        this.apiClient = new ArxivApiClient(createHttpClient, new ServiceRequestGate(REQUEST_INTERVAL, timeProvider), timeProvider, logger);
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

    #endregion

    #region Implementation of IPublicationSearch

    public Task<PublicationSearchResult> SearchAsync(PublicationQuery query, Action<ToolProgress> reportProgress, CancellationToken token) => this.apiClient.QueryAsync(ArxivQuery.Build(query), () => reportProgress(new ToolProgress(TB("Waiting, since arXiv allows only one request every three seconds"))), token);

    #endregion
}