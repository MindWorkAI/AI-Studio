using AIStudio.Settings.DataModel;
using AIStudio.Tools.Services.Indexing;

namespace AIStudio.Tools.Services;

/// <remarks>
/// The one way to a mail server for everybody outside the indexing, e.g., for showing a mail as it is
/// on the server. Nobody else needs to know the password, whether a sign-in was refused, or that
/// something waits for new mails over the same connection.
/// </remarks>
public sealed partial class DataSourceEmbeddingService
{
    private MailboxIndexer MailboxIndexer => this.indexers.OfType<MailboxIndexer>().Single();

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
    public async Task<MailboxLeaseResult<T>> UseMailboxConnectionAsync<T>(string mailboxId, TimeSpan waitLimit, Func<MailboxLease, Task<T>> useAsync, CancellationToken stopToken)
    {
        if (this.FindMailbox(mailboxId) is null)
            return new(MailboxLeaseStatus.NOT_AVAILABLE);

        // Without it, nobody knows whether the server refused to sign in before:
        var indexStore = await databaseClientProvider.GetIndexStoreAsync(stopToken);
        if (!indexStore.IsAvailable)
            return new(MailboxLeaseStatus.NOT_AVAILABLE);

        //
        // A sign-in which is refused writes to the index store, which a backup copies during a pause,
        // cf. PauseIndexingAsync:
        //
        try
        {
            await this.pauses.WaitWhilePausedAsync(stopToken).WaitAsync(waitLimit, stopToken);
        }
        catch (TimeoutException)
        {
            return new(MailboxLeaseStatus.BUSY);
        }

        var result = await this.MailboxIndexer.LeaseAsync(indexStore, mailboxId, () => this.FindMailbox(mailboxId), waitLimit, useAsync, stopToken);
        if (result.Status is MailboxLeaseStatus.SIGN_IN_REFUSED)
            await this.ShowRefusedSignInAsync(mailboxId);

        return result;
    }

    private DataSourceMailbox? FindMailbox(string mailboxId) => this.TryGetConfiguredIndexedSource(mailboxId, out var dataSource) && dataSource is DataSourceMailbox mailbox ? mailbox : null;

    /// <summary>
    /// Makes the row of a mailbox say that its server refused to sign in.
    /// </summary>
    /// <remarks>
    /// The run finds the refusal in the index store, so it signs in no more and only says why, as after
    /// a restart. A mailbox whose updates are paused stays paused.
    /// </remarks>
    private async Task ShowRefusedSignInAsync(string mailboxId)
    {
        if (this.FindMailbox(mailboxId) is not { UpdatesPausedSinceUtc: null } mailbox)
            return;

        if (this.statuses.TryGetValue(mailboxId, out var status) && IsWaitingForSignIn(status))
            return;

        await this.QueueDataSourceAsync(mailbox, true, DataSourceEmbeddingRefreshMode.TOOL_REQUEST);
    }
}