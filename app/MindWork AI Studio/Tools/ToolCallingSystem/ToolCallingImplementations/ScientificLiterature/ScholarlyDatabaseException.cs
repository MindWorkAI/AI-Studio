using System.Net;

using AIStudio.Tools.PluginSystem;
using AIStudio.Tools.Web;

namespace AIStudio.Tools.ToolCallingSystem.ToolCallingImplementations.ScientificLiterature;

/// <summary>
/// A database of scientific literature did not answer a request.
/// </summary>
/// <remarks>
/// The user and the model read the message, so it holds a text of AI Studio only, never one of the database: that one passed
/// no filter, and it may repeat the words of the search, which must not get into the log.
/// </remarks>
/// <param name="failure">Why the database did not answer.</param>
/// <param name="databaseName">The name of the database.</param>
/// <param name="availableAt">When the database may be asked again, or null when nobody knows.</param>
/// <param name="innerException">What went wrong, or null.</param>
internal sealed class ScholarlyDatabaseException(ScholarlyDatabaseFailure failure, string databaseName, DateTimeOffset? availableAt = null, Exception? innerException = null) : InvalidOperationException(GetMessage(failure, databaseName, availableAt), innerException)
{
    private static string TB(string fallbackEN) => I18N.I.T(fallbackEN, typeof(ScholarlyDatabaseException).Namespace, nameof(ScholarlyDatabaseException));

    /// <summary>
    /// Why the database did not answer.
    /// </summary>
    public ScholarlyDatabaseFailure Failure { get; } = failure;

    /// <summary>
    /// Tells why a request had to stay at home.
    /// </summary>
    /// <param name="refusal">The refusal of the gate.</param>
    /// <param name="databaseName">The name of the database.</param>
    public static ScholarlyDatabaseException Of(ServiceRequestRefusedException refusal, string databaseName) => new(refusal.Reason switch
    {
        ServiceRequestRefusal.SERVICE_REFUSED_ACCESS => ScholarlyDatabaseFailure.ACCESS_REFUSED,
        ServiceRequestRefusal.SERVICE_ASKED_TO_WAIT => ScholarlyDatabaseFailure.ASKED_TO_WAIT,

        _ => ScholarlyDatabaseFailure.TOO_MANY_REQUESTS_WAITING,
    }, databaseName, refusal.AvailableAt, refusal);

    /// <summary>
    /// Tells why a database answered with an error status.
    /// </summary>
    /// <param name="statusCode">The status of the answer.</param>
    /// <param name="databaseName">The name of the database.</param>
    /// <param name="availableAt">When the database may be asked again, see ServiceRequestTurn.ReportStatus, or null when nothing keeps from it.</param>
    public static ScholarlyDatabaseException Of(HttpStatusCode statusCode, string databaseName, DateTimeOffset? availableAt) => new(statusCode switch
    {
        HttpStatusCode.Forbidden => ScholarlyDatabaseFailure.ACCESS_REFUSED,
        HttpStatusCode.TooManyRequests or HttpStatusCode.ServiceUnavailable => ScholarlyDatabaseFailure.ASKED_TO_WAIT,

        _ => ScholarlyDatabaseFailure.ERROR,
    }, databaseName, availableAt);

    private static string GetMessage(ScholarlyDatabaseFailure failure, string databaseName, DateTimeOffset? availableAt)
    {
        var time = availableAt?.ToLocalTime().ToString("g", I18N.I.Culture);
        return failure switch
        {
            ScholarlyDatabaseFailure.UNREACHABLE => string.Format(TB("{0} could not be reached."), databaseName),
            ScholarlyDatabaseFailure.TIMED_OUT => string.Format(TB("{0} did not answer in time."), databaseName),
            ScholarlyDatabaseFailure.ACCESS_REFUSED when time is not null => string.Format(TB("{0} refused access. AI Studio sends no further requests there until {1}."), databaseName, time),
            ScholarlyDatabaseFailure.ACCESS_REFUSED => string.Format(TB("{0} refused access."), databaseName),
            ScholarlyDatabaseFailure.ASKED_TO_WAIT when time is not null => string.Format(TB("{0} accepts no further requests until {1}."), databaseName, time),
            ScholarlyDatabaseFailure.ASKED_TO_WAIT => string.Format(TB("{0} accepts no further requests at the moment."), databaseName),
            ScholarlyDatabaseFailure.TOO_MANY_REQUESTS_WAITING => string.Format(TB("Too many requests are already waiting for {0}, so this one was not sent."), databaseName),

            _ => string.Format(TB("{0} could not process the request."), databaseName),
        };
    }
}