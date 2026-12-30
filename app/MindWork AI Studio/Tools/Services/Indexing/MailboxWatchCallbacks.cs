namespace AIStudio.Tools.Services.Indexing;

/// <summary>
/// Whom a MailboxWatch asks and tells.
/// </summary>
/// <param name="IsServerAllowed">Whether the organization allows the mail server with the given host name at this moment.</param>
/// <param name="RequestRun">Asks the embedding service for a run of the mailbox with the given id.</param>
/// <param name="ReportUpToDate">Tells that the index of the mailbox with the given id held everything at the given time.</param>
/// <param name="ReportConnectionLost">Tells that the connection of the mailbox with the given id broke, so that a run signs in anew soon.</param>
internal sealed record MailboxWatchCallbacks(Func<string, bool> IsServerAllowed, Func<string, DataSourceEmbeddingRefreshMode, Task> RequestRun, Action<string, DateTimeOffset> ReportUpToDate, Action<string> ReportConnectionLost)
{
    /// <summary>
    /// Nobody to ask or tell, as long as no mailbox is tracked.
    /// </summary>
    public static readonly MailboxWatchCallbacks NONE = new(_ => false, (_, _) => Task.CompletedTask, (_, _) => { }, _ => { });
}