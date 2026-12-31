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
    private const string API_ADDRESS = "https://export.arxiv.org/api/query";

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
    /// Asks for papers.
    /// </summary>
    /// <param name="parameters">The parameters, as they stand behind the question mark of the address.</param>
    /// <param name="reportWaiting">Called when the request has to wait for its turn.</param>
    /// <param name="token">The cancellation token.</param>
    /// <returns>The papers, and how many match the request.</returns>
    /// <exception cref="ScholarlyDatabaseException">arXiv did not answer, or not in a way which helps.</exception>
    public async Task<PublicationSearchResult> QueryAsync(string parameters, Action reportWaiting, CancellationToken token)
    {
        if (this.FindAnswer(parameters) is { } keptAnswer)
            return keptAnswer;

        return await this.requests.RunAsync(parameters, async requestToken =>
        {
            var answer = await this.SendAsync(parameters, reportWaiting, requestToken);
            this.KeepAnswer(parameters, answer);
            return answer;
        }, token);
    }

    private async Task<PublicationSearchResult> SendAsync(string parameters, Action reportWaiting, CancellationToken token)
    {
        try
        {
            using var turn = await gate.EnterAsync(reportWaiting, token);
            return await this.SendInTurnAsync(parameters, turn, token);
        }
        catch (ServiceRequestRefusedException refusal)
        {
            throw ScholarlyDatabaseException.Of(refusal, ArxivDatabase.NAME);
        }
    }

    private async Task<PublicationSearchResult> SendInTurnAsync(string parameters, ServiceRequestTurn turn, CancellationToken token)
    {
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(token);
        timeout.CancelAfter(TIMEOUT);

        try
        {
            using var httpClient = createHttpClient();
            httpClient.Timeout = Timeout.InfiniteTimeSpan;

            using var request = new HttpRequestMessage(HttpMethod.Get, $"{API_ADDRESS}?{parameters}");
            request.Headers.TryAddWithoutValidation("User-Agent", HTMLParser.USER_AGENT);

            using var response = await httpClient.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, timeout.Token);
            if (!response.IsSuccessStatusCode)
            {
                turn.ReportStatus(response.StatusCode, response.Headers.RetryAfter);
                logger.LogWarning("The API of arXiv answered with an error. StatusCode={StatusCode}", (int)response.StatusCode);
                throw ScholarlyDatabaseException.Of(response.StatusCode, ArxivDatabase.NAME);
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

    private void KeepAnswer(string parameters, PublicationSearchResult result)
    {
        lock (this.answersLock)
        {
            foreach (var outdatedParameters in this.answers.Where(answer => !this.IsFresh(answer.Value)).Select(answer => answer.Key).ToList())
                this.answers.Remove(outdatedParameters);

            this.answers[parameters] = new KeptAnswer(result, timeProvider.GetTimestamp());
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
    private sealed record KeptAnswer(PublicationSearchResult Result, long ReceivedAt);
}