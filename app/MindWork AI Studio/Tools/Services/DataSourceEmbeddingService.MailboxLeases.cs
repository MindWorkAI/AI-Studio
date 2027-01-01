using AIStudio.Settings.DataModel;
using AIStudio.Tools.Databases.IndexStore;
using AIStudio.Tools.Services.Indexing;

namespace AIStudio.Tools.Services;

/// <remarks>
/// The one way to a mail server for everybody outside the indexing, e.g., for showing a mail as it is
/// on the server, or for moving it. Nobody else needs to know the password, whether a sign-in was refused, or that
/// something waits for new mails over the same connection.
/// </remarks>
public sealed partial class DataSourceEmbeddingService : IMailboxAccess
{
    private MailboxIndexer MailboxIndexer => this.indexers.OfType<MailboxIndexer>().Single();

    /// <inheritdoc/>
    public async Task<bool> SyncMailboxAsync(string mailboxId, CancellationToken token)
    {
        if (!await this.RequestMailboxSyncAsync(mailboxId))
            return false;

        await this.runQueue.WaitForRunAsync(mailboxId, token);
        return true;
    }

    /// <inheritdoc/>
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

    /// <inheritdoc/>
    public Task<MailboxLeaseResult<T>> ChangeMailboxAsync<T>(string mailboxId, TimeSpan waitLimit, Func<MailboxChangeLease, Task<T>> changeAsync, CancellationToken stopToken) =>
        this.ChangeMailboxAsync(mailboxId, indexStore => this.MailboxIndexer.ChangeAsync(indexStore, mailboxId, () => this.FindMailbox(mailboxId), waitLimit, this.pauses, changeAsync, stopToken), stopToken);

    /// <inheritdoc/>
    public Task<MailboxLeaseResult<T>> ChangeAccountAsync<T>(string mailboxId, TimeSpan waitLimit, Func<MailboxChangeLease, Task<T>> changeAsync, CancellationToken stopToken) =>
        this.ChangeMailboxAsync(mailboxId, indexStore => this.MailboxIndexer.ChangeAccountAsync(indexStore, mailboxId, () => this.FindMailbox(mailboxId), waitLimit, this.pauses, changeAsync, stopToken), stopToken);

    private async Task<MailboxLeaseResult<T>> ChangeMailboxAsync<T>(string mailboxId, Func<IndexStoreClient, Task<MailboxLeaseResult<T>>> changeAsync, CancellationToken stopToken)
    {
        if (this.FindMailbox(mailboxId) is null)
            return new(MailboxLeaseStatus.NOT_AVAILABLE);

        // Without it, the index could not follow, and the next sync would take the moved mails for deleted ones:
        var indexStore = await databaseClientProvider.GetIndexStoreAsync(stopToken);
        if (!indexStore.IsAvailable)
            return new(MailboxLeaseStatus.NOT_AVAILABLE);

        var result = await changeAsync(indexStore);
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