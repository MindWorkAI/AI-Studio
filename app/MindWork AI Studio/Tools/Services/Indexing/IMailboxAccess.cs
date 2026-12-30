namespace AIStudio.Tools.Services.Indexing;

/// <summary>
/// What everybody outside the indexing may ask of a mailbox beyond its index.
/// </summary>
/// <remarks>
/// DataSourceEmbeddingService does this for the app. Tests put a scripted mail server in its place.
/// </remarks>
public interface IMailboxAccess
{
    /// <summary>
    /// Works with the connection of a mailbox, once nobody else does.
    /// </summary>
    /// <remarks>
    /// Usually, a connection is there already, which a sync signed in with. When there is none, e.g.,
    /// since the user paused the updates of the mailbox, this signs in, in a single attempt, and never
    /// after a refused one. During a sync, it is the turn of the work after the current step, which
    /// takes a few minutes at most.<br/><br/>
    /// A sync waits until the work is done, so keep it short: after a minute, the connection is closed.
    /// Write to the index only after this returned, and never while the indexing is paused.
    /// </remarks>
    /// <param name="mailboxId">The id of the mailbox.</param>
    /// <param name="waitLimit">How long to wait at most until it is the turn of the work, or Timeout.InfiniteTimeSpan.</param>
    /// <param name="useAsync">The work. It hands MailboxLease.CommandToken to every command, and deals itself with what the server refuses while the connection goes on working, e.g., a folder which is gone. When an exception leaves the work, the connection is closed.</param>
    /// <param name="stopToken">Tells that the caller lost interest. It ends the waiting right away, and the work where it calls MailboxLease.ThrowIfStopped.</param>
    /// <typeparam name="T">What the work returns.</typeparam>
    /// <returns>What came of it. Whether the work is done tells the status.</returns>
    /// <exception cref="OperationCanceledException">The caller lost interest.</exception>
    public Task<MailboxLeaseResult<T>> UseMailboxConnectionAsync<T>(string mailboxId, TimeSpan waitLimit, Func<MailboxLease, Task<T>> useAsync, CancellationToken stopToken);

    /// <summary>
    /// Syncs a mailbox, and waits until that sync is over.
    /// </summary>
    /// <remarks>
    /// The sync runs like one at the interval, cf. DataSourceEmbeddingService.RequestMailboxSyncAsync,
    /// and waits for its turn behind other data sources. It may not have got through everything, e.g.,
    /// during the first sync of a large mailbox, or since the connection broke.
    /// </remarks>
    /// <param name="mailboxId">The id of the mailbox.</param>
    /// <param name="token">Ends the wait, but not the sync.</param>
    /// <returns>True when a sync ran; false when none may, e.g., since the updates of the mailbox are paused.</returns>
    /// <exception cref="OperationCanceledException">The token ended the wait.</exception>
    public Task<bool> SyncMailboxAsync(string mailboxId, CancellationToken token);
}