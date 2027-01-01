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
    /// Works with the connection of a mailbox, once nobody else does. Use it to read, and ChangeMailboxAsync to change mails.
    /// </summary>
    /// <remarks>
    /// Usually, a connection is there already, which a sync signed in with. When there is none, e.g.,
    /// since the user paused the updates of the mailbox, this signs in, in a single attempt, and never
    /// after a refused one. During a sync, it is the turn of the work after the current step, which
    /// takes a few minutes at most.<br/><br/>
    /// A sync waits until the work is done, so keep it short: after a minute, the connection is closed.
    /// The work writes nothing to the index, which a backup may copy meanwhile: what it found out, e.g.,
    /// that a mail is gone, reaches the index with the next sync.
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
    /// Changes mails with the connection of a mailbox, once nobody else works with it, and lets the index follow.
    /// </summary>
    /// <remarks>
    /// The connection comes about as with UseMailboxConnectionAsync. Neither a sync nor a backup reads the
    /// index before the work is done. Therefore, change the index before the work returns, and end it
    /// when MailboxChangeLease.ShouldEnd says so, even in the middle of a large change: carry on with
    /// another call then, which waits its turn.
    /// </remarks>
    /// <param name="mailboxId">The id of the mailbox.</param>
    /// <param name="waitLimit">How long to wait at most until it is the turn of the work, or Timeout.InfiniteTimeSpan.</param>
    /// <param name="changeAsync">The work. It hands MailboxChangeLease.CommandToken to every command. When an exception leaves the work, the connection is closed. After MailboxLeaseStatus.TIMED_OUT and CONNECTION_FAILED, nobody knows whether the server carried out the last command.</param>
    /// <param name="stopToken">Tells that the user stopped the change. It ends the waiting right away; the work asks MailboxChangeLease.ShouldEnd.</param>
    /// <typeparam name="T">What the work returns.</typeparam>
    /// <returns>What came of it. Whether the work is done tells the status.</returns>
    /// <exception cref="OperationCanceledException">The user stopped the change before it was the turn of the work.</exception>
    public Task<MailboxLeaseResult<T>> ChangeMailboxAsync<T>(string mailboxId, TimeSpan waitLimit, Func<MailboxChangeLease, Task<T>> changeAsync, CancellationToken stopToken);

    /// <summary>
    /// Changes what all mailboxes of an account have in common, such as the name of a folder, once nobody works with any of them.
    /// </summary>
    /// <remarks>
    /// The same as ChangeMailboxAsync, except that the other mailboxes of the account are not synced meanwhile
    /// either. So let their indexes follow as well, cf. MailAccount.OtherMailboxIds: a sync which read one in
    /// between would find a folder gone and another one new.<br/><br/>
    /// It keeps several mailboxes waiting, so use it only where that is needed.
    /// </remarks>
    /// <param name="mailboxId">The id of the mailbox whose connection does the work.</param>
    /// <param name="waitLimit">How long to wait at most until it is the turn of the work, or Timeout.InfiniteTimeSpan.</param>
    /// <param name="changeAsync">The work, cf. ChangeMailboxAsync.</param>
    /// <param name="stopToken">Tells that the user stopped the change, cf. ChangeMailboxAsync.</param>
    /// <typeparam name="T">What the work returns.</typeparam>
    /// <returns>What came of it. Whether the work is done tells the status.</returns>
    /// <exception cref="OperationCanceledException">The user stopped the change before it was the turn of the work.</exception>
    public Task<MailboxLeaseResult<T>> ChangeAccountAsync<T>(string mailboxId, TimeSpan waitLimit, Func<MailboxChangeLease, Task<T>> changeAsync, CancellationToken stopToken);

    /// <summary>
    /// When the index of a mailbox last held everything the server had.
    /// </summary>
    /// <param name="mailboxId">The id of the mailbox.</param>
    /// <returns>The time, or null when nobody knows it.</returns>
    public DateTimeOffset? GetLastSyncUtc(string mailboxId);

    /// <summary>
    /// Asks for a sync of a mailbox, without waiting for it.
    /// </summary>
    /// <param name="mailboxId">The id of the mailbox.</param>
    /// <returns>True when a sync is on its way; false when none may run, e.g., since the updates of the mailbox are paused.</returns>
    public Task<bool> RequestMailboxSyncAsync(string mailboxId);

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