using AIStudio.Tools.PluginSystem;

namespace AIStudio.Tools.ToolCallingSystem.ToolCallingImplementations.ScientificLiterature;

/// <summary>
/// Tests whether a database answers from here, in the same way for every database.
/// </summary>
/// <remarks>
/// The network of an organization may block one server of a database and allow another, so each part is asked for on its
/// own, also after another one failed. Only a database which wants no requests right now ends the test early: another
/// request would make it worse.
/// </remarks>
internal static class ScholarlyBackendTest
{
    private static string TA(string fallbackEN) => I18N.I.TA(fallbackEN, typeof(ScholarlyBackendTest).Namespace, nameof(ScholarlyBackendTest));

    /// <summary>
    /// How long a single request may take. The user waits for it, so it is shorter than for a search in a chat.
    /// </summary>
    internal static readonly TimeSpan REQUEST_TIMEOUT = TimeSpan.FromSeconds(20);

    /// <summary>
    /// How long the whole test may take. More than the requests of a test need, unless they wait behind those of a chat.
    /// </summary>
    internal static readonly TimeSpan MAX_DURATION = TimeSpan.FromSeconds(60);

    /// <summary>
    /// Tests a database.
    /// </summary>
    /// <param name="databaseName">The name of the database.</param>
    /// <param name="checks">What to ask, in this order.</param>
    /// <param name="timeProvider">Tells the time.</param>
    /// <param name="logger">The logger.</param>
    /// <param name="token">The cancellation token.</param>
    /// <returns>What the test showed.</returns>
    public static async Task<ToolBackendTestResult> RunAsync(string databaseName, IReadOnlyList<ScholarlyBackendCheck> checks, TimeProvider timeProvider, ILogger logger, CancellationToken token)
    {
        using var timeLimit = new CancellationTokenSource(MAX_DURATION, timeProvider);
        using var testCancellation = CancellationTokenSource.CreateLinkedTokenSource(token, timeLimit.Token);
        var results = new List<ToolBackendCheck>(checks.Count);
        try
        {
            foreach (var check in checks)
                results.Add(new() { Part = check.Part, Server = check.Server, Outcome = await CheckAsync(databaseName, check, logger, testCancellation.Token) });
        }
        catch (ScholarlyDatabaseException exception)
        {
            logger.LogInformation("The test of a database had to be postponed. Database={Database}, Reason={Reason}", databaseName, exception.Failure);
            return ToolBackendTestResult.Postponed(DescribePause(exception));
        }
        catch (OperationCanceledException) when (!token.IsCancellationRequested)
        {
            // Each request has a timeout of its own, so the time went by while others were waiting in front:
            logger.LogInformation("The test of a database had to be postponed. Database={Database}, Reason={Reason}", databaseName, ScholarlyDatabaseFailure.TOO_MANY_REQUESTS_WAITING);
            return ToolBackendTestResult.Postponed(new ScholarlyDatabaseException(ScholarlyDatabaseFailure.TOO_MANY_REQUESTS_WAITING, databaseName).Message);
        }

        logger.LogInformation("Tested a database. Database={Database}, Outcomes={Outcomes}", databaseName, string.Join(", ", results.Select(result => $"{result.Part}: {result.Outcome}")));
        return ToolBackendTestResult.Of(results);
    }

    /// <summary>
    /// Asks for one part.
    /// </summary>
    /// <exception cref="ScholarlyDatabaseException">The database wants no requests right now.</exception>
    private static async Task<ToolBackendCheckOutcome> CheckAsync(string databaseName, ScholarlyBackendCheck check, ILogger logger, CancellationToken token)
    {
        try
        {
            await check.AskAsync(token);
            return ToolBackendCheckOutcome.AVAILABLE;
        }
        catch (ScholarlyDatabaseException exception) when (exception.Failure is ScholarlyDatabaseFailure.UNREACHABLE)
        {
            return ToolBackendCheckOutcome.UNREACHABLE;
        }
        catch (ScholarlyDatabaseException exception) when (exception.Failure is ScholarlyDatabaseFailure.TIMED_OUT)
        {
            return ToolBackendCheckOutcome.TIMED_OUT;
        }
        catch (ScholarlyDatabaseException exception) when (exception.Failure is ScholarlyDatabaseFailure.ERROR)
        {
            return ToolBackendCheckOutcome.ERROR;
        }
        catch (Exception exception) when (exception is not (ScholarlyDatabaseException or OperationCanceledException))
        {
            // Nobody expects this one, but a test which fails must not take the settings dialog along:
            logger.LogError(exception, "The test of a database failed. Database={Database}, Part={Part}", databaseName, check.Part);
            return ToolBackendCheckOutcome.ERROR;
        }
    }

    private static string DescribePause(ScholarlyDatabaseException exception) => exception.Failure is ScholarlyDatabaseFailure.ACCESS_REFUSED
        ? $"{exception.Message} {TA("There are two possible reasons: too many requests came from your network, or a filter in your network blocks the access. If it happens again later, ask your IT department.")}"
        : exception.Message;
}