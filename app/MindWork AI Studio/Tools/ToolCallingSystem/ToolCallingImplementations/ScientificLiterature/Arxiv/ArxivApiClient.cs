using AIStudio.Tools.Web;

namespace AIStudio.Tools.ToolCallingSystem.ToolCallingImplementations.ScientificLiterature.Arxiv;

/// <summary>
/// Sends requests to the API of arXiv.
/// </summary>
/// <remarks>
/// arXiv asks its users to keep answers, since new papers appear once a day. So an answer serves the same request again for
/// half an hour, in memory only: a search tells what somebody works on, which nobody expects on the disk. A model
/// comparison runs the same search several times at once, and those requests share a single one.
/// </remarks>
/// <param name="createHttpClient">Creates the connection for a request.</param>
/// <param name="gate">Keeps the requests within the limits of arXiv.</param>
/// <param name="timeProvider">Tells the time.</param>
/// <param name="logger">The logger.</param>
internal sealed class ArxivApiClient(Func<HttpClient> createHttpClient, ServiceRequestGate gate, TimeProvider timeProvider, ILogger logger)
{
    /// <summary>
    /// The host which arXiv provides for programs.
    /// </summary>
    internal const string SERVER = "export.arxiv.org";

    private const string API_ADDRESS = $"https://{SERVER}/api/query";

    /// <summary>
    /// What a test asks for: one paper by an author of whom arXiv holds some. The answer is small, and nothing in the request comes from the user.
    /// </summary>
    private const string TEST_PARAMETERS = "search_query=au:einstein&max_results=1";

    /// <summary>
    /// The largest answer to read. Papers of large collaborations name thousands of authors, so even a short list may take a few megabytes.
    /// </summary>
    private const int MAX_ANSWER_BYTES = 16 * 1024 * 1024;

    /// <summary>
    /// How many answers to keep.
    /// </summary>
    internal const int MAX_KEPT_ANSWERS = 100;

    /// <summary>
    /// How long an answer serves the same request again.
    /// </summary>
    internal static readonly TimeSpan ANSWER_LIFETIME = TimeSpan.FromMinutes(30);

    private static readonly TimeSpan TIMEOUT = TimeSpan.FromSeconds(60);

    private readonly SharedRequests<string, PublicationSearchResult> requests = new();
    private readonly Lock answersLock = new();
    private readonly Dictionary<string, KeptAnswer> answers = new(StringComparer.Ordinal);

    /// <summary>
    /// Searches for papers.
    /// </summary>
    /// <param name="query">What to search for.</param>
    /// <param name="reportWaiting">Called when the request has to wait for its turn.</param>
    /// <param name="token">The cancellation token.</param>
    /// <returns>The papers, each in its latest version, and how many match the query.</returns>
    /// <exception cref="ScholarlyDatabaseException">arXiv did not answer, or not in a way which helps.</exception>
    public Task<PublicationSearchResult> SearchAsync(PublicationQuery query, Action reportWaiting, CancellationToken token) => this.QueryAsync(ArxivQuery.Build(query), holdsLatestVersions: true, reportWaiting, token);

    /// <summary>
    /// Finds a single paper.
    /// </summary>
    /// <remarks>
    /// A model usually reads a paper which a search found a moment before, so the answers kept are asked first.
    /// </remarks>
    /// <param name="id">The ID of the paper. Without a version, the latest one is found.</param>
    /// <param name="reportWaiting">Called when the request has to wait for its turn.</param>
    /// <param name="token">The cancellation token.</param>
    /// <returns>The paper in the version asked for, or null when arXiv does not have it.</returns>
    /// <exception cref="ScholarlyDatabaseException">arXiv did not answer, or not in a way which helps.</exception>
    public async Task<Publication?> FindPaperAsync(ArxivId id, Action reportWaiting, CancellationToken token)
    {
        if (this.FindKeptPaper(id) is { } keptPaper)
            return keptPaper;

        // The API answers an ID from before April 2007 with an error once it names a version:
        var askedId = id.HasArchive ? id with { Version = null } : id;
        var answer = await this.QueryAsync($"id_list={askedId.NumberAndVersion}&max_results=1", askedId.Version is null, reportWaiting, token);
        return answer.Publications.Select(publication => InVersionOf(id, publication)).FirstOrDefault(publication => publication is not null);
    }

    /// <summary>
    /// Finds out whether the API answers.
    /// </summary>
    /// <remarks>
    /// Always sends a request: an answer kept from before, or one shared with a search which runs right now, says little
    /// about the connection.
    /// </remarks>
    /// <param name="timeout">How long arXiv may take for the answer.</param>
    /// <param name="reportWaiting">Called when the request has to wait for its turn.</param>
    /// <param name="token">The cancellation token.</param>
    /// <exception cref="ScholarlyDatabaseException">arXiv did not answer, or not with a paper.</exception>
    public async Task TestAsync(TimeSpan timeout, Action reportWaiting, CancellationToken token)
    {
        var answer = await this.SendAsync(TEST_PARAMETERS, timeout, reportWaiting, token);
        if (answer.Publications.Count is 0)
            throw new ScholarlyDatabaseException(ScholarlyDatabaseFailure.ERROR, ArxivDatabase.NAME);
    }

    private async Task<PublicationSearchResult> QueryAsync(string parameters, bool holdsLatestVersions, Action reportWaiting, CancellationToken token)
    {
        if (this.FindAnswer(parameters) is { } keptAnswer)
            return keptAnswer;

        return await this.requests.RunAsync(parameters, async requestToken =>
        {
            var answer = await this.SendAsync(parameters, TIMEOUT, reportWaiting, requestToken);
            this.KeepAnswer(parameters, answer, holdsLatestVersions);
            return answer;
        }, token);
    }

    private async Task<PublicationSearchResult> SendAsync(string parameters, TimeSpan requestTimeout, Action reportWaiting, CancellationToken token)
    {
        try
        {
            using var turn = await gate.EnterAsync(reportWaiting, token);
            return await this.SendInTurnAsync(parameters, requestTimeout, turn, token);
        }
        catch (ServiceRequestRefusedException refusal)
        {
            throw ScholarlyDatabaseException.Of(refusal, ArxivDatabase.NAME);
        }
    }

    private async Task<PublicationSearchResult> SendInTurnAsync(string parameters, TimeSpan requestTimeout, ServiceRequestTurn turn, CancellationToken token)
    {
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(token);
        timeout.CancelAfter(requestTimeout);

        try
        {
            using var httpClient = createHttpClient();
            httpClient.Timeout = Timeout.InfiniteTimeSpan;

            using var request = new HttpRequestMessage(HttpMethod.Get, $"{API_ADDRESS}?{parameters}");
            request.Headers.TryAddWithoutValidation("User-Agent", HTMLParser.USER_AGENT);

            using var response = await httpClient.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, timeout.Token);
            if (!response.IsSuccessStatusCode)
            {
                var availableAt = turn.ReportStatus(response.StatusCode, response.Headers.RetryAfter);
                logger.LogWarning("The API of arXiv answered with an error. StatusCode={StatusCode}", (int)response.StatusCode);
                throw ScholarlyDatabaseException.Of(response.StatusCode, ArxivDatabase.NAME, availableAt);
            }

            return ArxivFeedReader.Read(await HttpContentReader.ReadAsStringWithLimitAsync(response.Content, MAX_ANSWER_BYTES, timeout.Token));
        }
        catch (OperationCanceledException exception) when (!token.IsCancellationRequested)
        {
            throw new ScholarlyDatabaseException(ScholarlyDatabaseFailure.TIMED_OUT, ArxivDatabase.NAME, innerException: exception);
        }
        catch (Exception exception) when (exception is HttpRequestException or IOException)
        {
            throw new ScholarlyDatabaseException(ScholarlyDatabaseFailure.UNREACHABLE, ArxivDatabase.NAME, innerException: exception);
        }
        catch (FormatException exception)
        {
            logger.LogWarning(exception, "AI Studio could not read an answer of the API of arXiv.");
            throw new ScholarlyDatabaseException(ScholarlyDatabaseFailure.ERROR, ArxivDatabase.NAME, innerException: exception);
        }
    }

    private PublicationSearchResult? FindAnswer(string parameters)
    {
        lock (this.answersLock)
            return this.answers.TryGetValue(parameters, out var answer) && this.IsFresh(answer) ? answer.Result : null;
    }

    /// <summary>
    /// Looks for a paper in the answers kept. An answer to a question for a certain version does not tell which one is the latest.
    /// </summary>
    private Publication? FindKeptPaper(ArxivId id)
    {
        lock (this.answersLock)
        {
            return this.answers.Values
                .Where(answer => this.IsFresh(answer) && (answer.HoldsLatestVersions || id.Version is not null))
                .SelectMany(answer => answer.Result.Publications)
                .Select(publication => InVersionOf(id, publication))
                .FirstOrDefault(publication => publication is not null);
        }
    }

    /// <summary>
    /// The paper in the version asked for, or null when the answer describes another paper or another version.
    /// </summary>
    /// <remarks>
    /// Of a paper from before April 2007, the API describes the latest version only. Its earlier versions are taken to have
    /// the same title, authors, and abstract, since nothing else is to be had.
    /// </remarks>
    private static Publication? InVersionOf(ArxivId id, Publication publication)
    {
        if (!ArxivId.TryParse(publication.Id, out var foundId) || foundId.Number != id.Number)
            return null;

        if (id.Version is null || id.Version == foundId.Version)
            return publication;

        return id.HasArchive && id.Version < foundId.Version ? publication with { Id = id.ToString(), Address = id.AbstractAddress } : null;
    }

    private void KeepAnswer(string parameters, PublicationSearchResult result, bool holdsLatestVersions)
    {
        lock (this.answersLock)
        {
            foreach (var outdatedParameters in this.answers.Where(answer => !this.IsFresh(answer.Value)).Select(answer => answer.Key).ToList())
                this.answers.Remove(outdatedParameters);

            this.answers[parameters] = new KeptAnswer(result, timeProvider.GetTimestamp(), holdsLatestVersions);
            if (this.answers.Count > MAX_KEPT_ANSWERS)
                this.answers.Remove(this.answers.MinBy(answer => answer.Value.ReceivedAt).Key);
        }
    }

    private bool IsFresh(KeptAnswer answer) => timeProvider.GetElapsedTime(answer.ReceivedAt) < ANSWER_LIFETIME;

    /// <summary>
    /// An answer of the API.
    /// </summary>
    /// <param name="Result">The papers, and how many match the request.</param>
    /// <param name="ReceivedAt">When the answer came, as a timestamp of the clock.</param>
    /// <param name="HoldsLatestVersions">Whether it describes each paper in its latest version, since the request named none.</param>
    private sealed record KeptAnswer(PublicationSearchResult Result, long ReceivedAt, bool HoldsLatestVersions);
}