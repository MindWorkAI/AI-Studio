using AIStudio.Tools.Services;
using AIStudio.Tools.Services.Indexing;

namespace AIStudio.Tests.Tools.Mail;

/// <summary>
/// Reaches the scripted mailbox of a test as the app reaches a real one, cf. DataSourceEmbeddingService.
/// </summary>
/// <param name="sync">The mailbox.</param>
internal sealed class SyncedMailboxAccess(MailboxSync sync) : IMailboxAccess
{
    /// <summary>
    /// Whether AI Studio may sync the mailbox, which it may not while the user paused its updates.
    /// </summary>
    public bool AllowsSync { get; init; } = true;

    /// <summary>
    /// What everybody gets instead of the connection, or null when the server can be reached.
    /// </summary>
    public MailboxLeaseStatus? Refusal { get; init; }

    public int Leases { get; private set; }

    public int Syncs { get; private set; }

    /// <summary>
    /// How often somebody asked for a sync without waiting for it. Nobody carries it out.
    /// </summary>
    public int RequestedSyncs => this.RequestedSyncIds.Count;

    /// <summary>
    /// The mailboxes somebody asked a sync for in this way.
    /// </summary>
    public List<string> RequestedSyncIds { get; } = [];

    public async Task<MailboxLeaseResult<T>> UseMailboxConnectionAsync<T>(string mailboxId, TimeSpan waitLimit, Func<MailboxLease, Task<T>> useAsync, CancellationToken stopToken)
    {
        this.Leases++;
        return this.Refusal is { } refusal ? new(refusal) : await sync.LeaseAsync(useAsync, waitLimit, stopToken);
    }

    public async Task<MailboxLeaseResult<T>> ChangeMailboxAsync<T>(string mailboxId, TimeSpan waitLimit, Func<MailboxChangeLease, Task<T>> changeAsync, CancellationToken stopToken)
    {
        this.Leases++;
        return this.Refusal is { } refusal ? new(refusal) : await sync.ChangeAsync(changeAsync, waitLimit, stopToken);
    }

    public async Task<MailboxLeaseResult<T>> ChangeAccountAsync<T>(string mailboxId, TimeSpan waitLimit, Func<MailboxChangeLease, Task<T>> changeAsync, CancellationToken stopToken)
    {
        this.Leases++;
        return this.Refusal is { } refusal ? new(refusal) : await sync.ChangeAccountAsync(changeAsync, waitLimit, stopToken);
    }

    public DateTimeOffset? GetLastSyncUtc(string mailboxId) => null;

    public Task<bool> RequestMailboxSyncAsync(string mailboxId)
    {
        if (this.AllowsSync)
            this.RequestedSyncIds.Add(mailboxId);

        return Task.FromResult(this.AllowsSync);
    }

    public async Task<bool> SyncMailboxAsync(string mailboxId, CancellationToken token)
    {
        if (!this.AllowsSync)
            return false;

        this.Syncs++;
        await sync.RunAsync(DataSourceEmbeddingRefreshMode.TOOL_REQUEST);
        return true;
    }
}