using AIStudio.Settings.DataModel;
using AIStudio.Tools.Mail;

namespace AIStudio.Tools.Services.Indexing;

/// <summary>
/// The watches of all mailboxes which AI Studio tracks, one connection each, cf. MailboxWatch.
/// </summary>
/// <remarks>
/// A mailbox nobody tracks has no watch, e.g., since the user paused its updates or switched the
/// automatic refresh off. A connection which a run leaves for it is closed.
/// </remarks>
/// <param name="timings">How often to look at each mailbox.</param>
/// <param name="logger">The logger of the embedding service.</param>
internal sealed class MailboxWatches(MailboxWatchTimings timings, ILogger logger)
{
    private readonly Lock stateLock = new();
    private readonly Dictionary<string, MailboxWatch> watches = new(StringComparer.OrdinalIgnoreCase);
    private MailboxWatchCallbacks callbacks = MailboxWatchCallbacks.NONE;

    /// <summary>
    /// Watches exactly the given mailboxes from now on, each one as soon as a run leaves its connection.
    /// </summary>
    /// <param name="mailboxIds">The ids of the mailboxes.</param>
    /// <param name="watchCallbacks">Whom to ask and tell.</param>
    public void Track(IEnumerable<string> mailboxIds, MailboxWatchCallbacks watchCallbacks)
    {
        var trackedIds = mailboxIds.ToHashSet(StringComparer.OrdinalIgnoreCase);
        List<MailboxWatch> endedWatches = [];
        lock (this.stateLock)
        {
            this.callbacks = watchCallbacks;
            foreach (var id in this.watches.Keys.Where(id => !trackedIds.Contains(id)).ToList())
                if (this.watches.Remove(id, out var watch))
                    endedWatches.Add(watch);

            foreach (var id in trackedIds)
                this.watches.TryAdd(id, new(id, timings, logger));
        }

        foreach (var watch in endedWatches)
            watch.Stop();
    }

    /// <summary>
    /// Stops watching one mailbox. Its connection closes in the background.
    /// </summary>
    /// <param name="mailboxId">The id of the mailbox.</param>
    public void Stop(string mailboxId)
    {
        MailboxWatch? watch;
        lock (this.stateLock)
            this.watches.Remove(mailboxId, out watch);

        watch?.Stop();
    }

    /// <summary>
    /// Stops watching any mailbox.
    /// </summary>
    public void StopAll()
    {
        List<MailboxWatch> endedWatches;
        lock (this.stateLock)
        {
            endedWatches = [..this.watches.Values];
            this.watches.Clear();
        }

        foreach (var watch in endedWatches)
            watch.Stop();
    }

    /// <inheritdoc cref="MailboxWatch.KeepAsync" />
    public async Task KeepAsync(ImapMailboxConnector connector, WatchedMailbox watched)
    {
        if (this.Find(watched.Mailbox.Id, out var watchCallbacks) is { } watch)
            await watch.KeepAsync(connector, watched, watchCallbacks);
        else
            await connector.DisposeAsync();
    }

    /// <inheritdoc cref="MailboxWatch.GiveBackAsync" />
    public async Task GiveBackAsync(TakenMailboxConnection taken)
    {
        if (this.Find(taken.Watched.Mailbox.Id, out var watchCallbacks) is { } watch)
            await watch.GiveBackAsync(taken, watchCallbacks);
        else
            await taken.Connector.DisposeAsync();
    }

    /// <inheritdoc cref="MailboxWatch.DropAsync" />
    public async Task DropAsync(TakenMailboxConnection taken)
    {
        if (this.Find(taken.Watched.Mailbox.Id, out var watchCallbacks) is { } watch)
            await watch.DropAsync(taken, watchCallbacks);
        else
            await taken.Connector.DisposeAsync();
    }

    /// <summary>
    /// Asks for a run which signs in anew, cf. MailboxWatch.ReportConnectionLost.
    /// </summary>
    /// <param name="mailboxId">The id of the mailbox.</param>
    public void ReportConnectionLost(string mailboxId)
    {
        if (this.Find(mailboxId, out var watchCallbacks) is { } watch)
            watch.ReportConnectionLost(watchCallbacks);
    }

    /// <summary>
    /// Whether the watch of a mailbox waits with a connection right now.
    /// </summary>
    /// <param name="mailboxId">The id of the mailbox.</param>
    public bool HoldsConnection(string mailboxId) => this.Find(mailboxId)?.HoldsConnection ?? false;

    /// <inheritdoc cref="MailboxWatch.TakeAsync" />
    public async Task<TakenMailboxConnection?> TakeAsync(DataSourceMailbox mailbox, CancellationToken token) => this.Find(mailbox.Id) is { } watch ? await watch.TakeAsync(mailbox, token) : null;

    /// <summary>
    /// Ends the connection of a mailbox, e.g., since the next run signs in anew.
    /// </summary>
    /// <param name="mailboxId">The id of the mailbox.</param>
    public Task EndAsync(string mailboxId) => this.Find(mailboxId)?.EndAsync() ?? Task.CompletedTask;

    /// <summary>
    /// Forgets that connections of a mailbox broke, cf. MailboxWatch.ForgetBreaks.
    /// </summary>
    /// <param name="mailboxId">The id of the mailbox.</param>
    public void ForgetBreaks(string mailboxId) => this.Find(mailboxId)?.ForgetBreaks();

    /// <summary>
    /// Whether a sync of a mailbox at the interval would find nothing, cf. MailboxWatch.IsUpToDate.
    /// </summary>
    /// <param name="mailboxId">The id of the mailbox.</param>
    /// <param name="nowUtc">The current time.</param>
    /// <returns>True when its watch knows that nothing changed.</returns>
    public bool IsUpToDate(string mailboxId, DateTimeOffset nowUtc) => this.Find(mailboxId)?.IsUpToDate(nowUtc) ?? false;

    private MailboxWatch? Find(string mailboxId)
    {
        lock (this.stateLock)
            return this.watches.GetValueOrDefault(mailboxId);
    }

    /// <summary>
    /// Finds the watch of a mailbox together with whom it asks and tells. Both come with the first tracked mailbox.
    /// </summary>
    private MailboxWatch? Find(string mailboxId, out MailboxWatchCallbacks watchCallbacks)
    {
        lock (this.stateLock)
        {
            watchCallbacks = this.callbacks;
            return this.watches.GetValueOrDefault(mailboxId);
        }
    }
}