using AIStudio.Settings;

namespace AIStudio.Tools.Services;

/// <remarks>
/// A watcher here is whatever an indexer uses to notice that one of its data sources changed, a file
/// system watcher for local files, an open connection and an interval for mailboxes. The indexers own
/// them; this service only decides when they run.
/// </remarks>
public sealed partial class DataSourceEmbeddingService
{
    /// <summary>
    /// The data sources which refused to be tracked, as the user interface heard of them last.
    /// </summary>
    private HashSet<string> refusedWatchers = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>
    /// Whether a data source refused to be tracked, so that only the check at the next start and a refresh by the user notice its changes.
    /// </summary>
    /// <param name="dataSourceId">The id of the data source.</param>
    /// <returns>True when its indexer gave up tracking it, e.g., for a folder whose file system reports no changes.</returns>
    public bool CannotWatch(string dataSourceId) => this.indexers.Any(indexer => indexer.CannotWatch(dataSourceId));

    /// <summary>
    /// Lets every indexer track changes to its data sources, or stops all tracking.
    /// </summary>
    /// <remarks>
    /// Tracking runs only while local data sources refresh on their own, and not before the startup
    /// hash check is done. A data source whose updates the user paused is never tracked, so its
    /// indexer stops tracking it. Such a data source still counts as configured everywhere else: its
    /// index can be searched.
    /// </remarks>
    private void RefreshWatchers()
    {
        if (!settingsManager.ConfigurationData.App.DataSourceIndexing.AutomaticRefresh)
        {
            this.RemoveAllWatchers();
            return;
        }

        if (Volatile.Read(ref this.startupHashCheckCompleted) == 0)
        {
            logger.LogDebug("File watchers are not activated yet because the startup persisted hash check has not completed.");
            this.RemoveAllWatchers();
            return;
        }

        var trackedSources = this.GetConfiguredIndexedSources().Where(dataSource => !dataSource.AreUpdatesPaused).ToList();
        foreach (var indexer in this.indexers)
            indexer.TrackChanges(trackedSources.Where(indexer.Supports).ToList(), this.RequestRunAsync, this.RecordUpToDate);

        this.PublishWhenRefusedWatchersChanged();
    }

    /// <summary>
    /// Tells the user interface once the data sources which refused to be tracked changed, cf. CannotWatch.
    /// </summary>
    /// <remarks>
    /// An indexer decides about a refusal only within TrackChanges and StopTracking, so every method
    /// here which calls one of them for good calls this afterward. RetryRefusedWatcher does not: the
    /// RefreshWatchers after it asks anew, and the note on the page would only flicker meanwhile.
    /// </remarks>
    private void PublishWhenRefusedWatchersChanged()
    {
        var refused = this.GetConfiguredIndexedSources()
            .Select(dataSource => dataSource.Id)
            .Where(this.CannotWatch)
            .ToHashSet(StringComparer.OrdinalIgnoreCase);

        if (!Interlocked.Exchange(ref this.refusedWatchers, refused).SetEquals(refused))
            PublishStatusChanged();
    }

    /// <summary>
    /// Lets the next RefreshWatchers ask a data source again whether it can be tracked, should it have refused before.
    /// </summary>
    /// <remarks>
    /// An indexer asks a data source which refused no more on its own, cf. IIndexedSourceIndexer.CannotWatch.
    /// A folder may refuse only for a while, though, e.g., a network drive while its VPN is not connected
    /// yet. A refresh which the user asks for is the moment to ask it again.
    /// </remarks>
    /// <param name="dataSourceId">The id of the data source.</param>
    private void RetryRefusedWatcher(string dataSourceId)
    {
        foreach (var indexer in this.indexers)
            if (indexer.CannotWatch(dataSourceId))
                indexer.StopTracking(dataSourceId);
    }

    private void RemoveWatcher(string dataSourceId)
    {
        foreach (var indexer in this.indexers)
            indexer.StopTracking(dataSourceId);

        this.PublishWhenRefusedWatchersChanged();
    }

    private void RemoveAllWatchers()
    {
        foreach (var indexer in this.indexers)
            indexer.StopTrackingAll();

        this.PublishWhenRefusedWatchersChanged();
    }

    private void DisposeWatchers()
    {
        foreach (var indexer in this.indexers)
            indexer.Dispose();
    }

    /// <summary>
    /// Queues the run an indexer asked for after it noticed a change, or because its interval came round.
    /// </summary>
    /// <param name="dataSourceId">The id of the data source which changed.</param>
    /// <param name="refreshMode">Why the indexer asks.</param>
    private async Task RequestRunAsync(string dataSourceId, DataSourceEmbeddingRefreshMode refreshMode)
    {
        if (!this.TryGetConfiguredIndexedSource(dataSourceId, out var dataSource))
            return;

        //
        // A change the watcher noticed before the user paused the updates, e.g., the first files of
        // a checkout, which waited for the debounce:
        //
        if (dataSource.AreUpdatesPaused)
        {
            logger.LogDebug("Skipped the requested run of data source '{DataSourceId}' because its updates are paused. RefreshMode={RefreshMode}.", dataSourceId, refreshMode);
            return;
        }

        if (this.statuses.TryGetValue(dataSourceId, out var status) && IsWaitingForSignIn(status))
        {
            logger.LogDebug("Skipped the requested run of data source '{DataSourceId}' because its sign-in failed and waits for the user. RefreshMode={RefreshMode}.", dataSourceId, refreshMode);
            return;
        }

        await this.QueueDataSourceAsync(dataSource, true, refreshMode);
    }

    /// <summary>
    /// When the index of a mailbox last held everything the server had, as the row of the mailbox shows it.
    /// </summary>
    /// <remarks>
    /// Either a sync ended then, or its indexer compared the folders and found nothing new. The index
    /// store knows only of the syncs, cf. MailboxSyncState, and the last one may be an hour ago in a
    /// mailbox where nothing happens.
    /// </remarks>
    /// <param name="mailboxId">The id of the mailbox.</param>
    /// <returns>The time, or null when the mailbox has no status yet, or was never synced completely.</returns>
    public DateTimeOffset? GetLastSyncUtc(string mailboxId) => this.statuses.GetValueOrDefault(mailboxId)?.LastSyncUtc;

    /// <summary>
    /// Shows that the index of a data source held everything at the given time, although no run looked.
    /// </summary>
    /// <param name="dataSourceId">The id of the data source.</param>
    /// <param name="upToDateUtc">When its indexer looked.</param>
    private void RecordUpToDate(string dataSourceId, DateTimeOffset upToDateUtc)
    {
        if (!this.statuses.TryGetValue(dataSourceId, out var status) || AsUpToDate(status, upToDateUtc) is not { } upToDateStatus)
            return;

        // Whatever changed the status in this very moment is newer, and the next look comes soon:
        if (this.statuses.TryUpdate(dataSourceId, upToDateStatus, status))
            PublishStatusChanged();
    }

    /// <summary>
    /// Moves the last sync of a status forward.
    /// </summary>
    /// <remarks>
    /// Only of a data source which is done. One which waits for a run or is in the middle of one is
    /// about to get a new status anyway, and a failed one shall not look as if all was well.
    /// </remarks>
    /// <param name="status">The current status of the data source.</param>
    /// <param name="upToDateUtc">When the index was found to hold everything.</param>
    /// <returns>The new status, or null when the current one stays.</returns>
    internal static DataSourceEmbeddingStatus? AsUpToDate(DataSourceEmbeddingStatus status, DateTimeOffset upToDateUtc) =>
        status is { State: DataSourceEmbeddingState.COMPLETED, LastSyncUtc: { } lastSyncUtc } && lastSyncUtc < upToDateUtc
            ? status with { LastSyncUtc = upToDateUtc }
            : null;

    /// <summary>
    /// Whether a data source waits for the user since its sign-in failed.
    /// </summary>
    /// <remarks>
    /// Then only the user starts its next run, by saving a new password or with a retry. The indexer
    /// would not sign in on any other run either, but every one of them would make the row of the
    /// data source change from failed to queued and back, every interval anew.
    /// </remarks>
    /// <param name="status">The current status of the data source.</param>
    internal static bool IsWaitingForSignIn(DataSourceEmbeddingStatus status) => status.Attention is DataSourceAttention.AUTH_FAILED;
}
