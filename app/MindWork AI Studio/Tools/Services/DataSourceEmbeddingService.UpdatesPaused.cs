using AIStudio.Settings;
using AIStudio.Tools.Services.Indexing;

namespace AIStudio.Tools.Services;

/// <remarks>
/// The user may pause the updates of a data source, e.g., before checking out an old branch of a Git
/// repository which a folder data source holds. Otherwise, the index would lose thousands of files,
/// only to embed them all again once the user checks out the branch from before. While its updates
/// are paused, a data source has neither a watcher nor an interval, and no run starts for it, whoever
/// asks for one. Its index stays as it is, so a search still finds what it holds.<br/><br/>
///
/// Not to be confused with the pause of the indexing as a whole, which a backup takes
/// (IndexingPauses), nor with the pause between two steps (PauseBetweenSteps). Only this service
/// decides about it, since it decides when runs start; the indexers never learn about it.
/// </remarks>
public sealed partial class DataSourceEmbeddingService
{
    /// <summary>
    /// Stops whatever runs or waits for a data source whose updates the user paused, and shows it as paused.
    /// </summary>
    /// <param name="dataSource">The data source, as the settings hold it now.</param>
    /// <param name="refreshMode">Why a run was asked for, for the log.</param>
    private async Task HoldPausedDataSourceAsync(IIndexedDataSource dataSource, DataSourceEmbeddingRefreshMode refreshMode)
    {
        logger.LogInformation(
            "Not running data source '{DataSourceName}' ({DataSourceId}), since its updates are paused. RefreshMode={RefreshMode}.",
            dataSource.Name,
            dataSource.Id,
            refreshMode);

        // Its watcher or its interval goes, so nothing asks for runs anymore:
        this.RefreshWatchers();

        //
        // A run which goes on, or waits in the queue, may well remove thousands of documents, e.g.,
        // the files of the branch the user is checking out right now. Once the run stopped, it shows
        // the data source as paused once more, whatever it published meanwhile, cf. QueuePendingDataSourceRunAsync:
        //
        this.runQueue.Clear(dataSource.Id);
        this.CancelActiveDataSourceRun(dataSource, "its updates were paused");
        this.passes.TryRemove(dataSource.Id, out _);

        await this.PublishPausedStatusAsync(dataSource, CancellationToken.None);
    }

    /// <summary>
    /// Shows a data source whose updates the user paused, with what its index holds.
    /// </summary>
    /// <remarks>
    /// Counts the stored documents without a run: preparing one would throw the stored index away,
    /// should the embedding settings have changed in the meantime, cf. EnsureCompatibleManifestAsync.
    /// Should the index store not answer, the row shows the data source as paused all the same, only
    /// without counts.
    /// </remarks>
    /// <param name="dataSource">The data source.</param>
    /// <param name="token">The cancellation token.</param>
    private async Task PublishPausedStatusAsync(IIndexedDataSource dataSource, CancellationToken token)
    {
        var indexedDocuments = 0;
        IReadOnlyList<DataSourceEmbeddingFailure> storedFailures = [];
        IReadOnlyList<DataSourceGitRepository> gitRepositories = [];
        try
        {
            var indexStore = await databaseClientProvider.GetIndexStoreAsync(token);
            if (indexStore.IsAvailable && this.TryGetIndexer(dataSource, out var indexer))
            {
                var manifest = await indexStore.GetManifestAsync(dataSource.Id, token);
                indexedDocuments = await indexer.CountStoredDocumentsAsync(indexStore, dataSource.Id, manifest, token);
                storedFailures = manifest.PermanentFailures.Select(failure => DocumentRunProgress.AsStoredFailure(failure.Key, failure.Value)).ToList();
                gitRepositories = await indexer.DescribeStoredGitRepositoriesAsync(indexStore, dataSource, token);
            }
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception exception)
        {
            logger.LogWarning(exception, "Could not count what the index holds of data source '{DataSourceName}' ({DataSourceId}), whose updates are paused.", dataSource.Name, dataSource.Id);
        }

        this.UpsertStatus(CreatePausedStatus(dataSource, indexedDocuments, storedFailures, this.statuses.GetValueOrDefault(dataSource.Id)) with { GitRepositories = gitRepositories });
    }

    /// <summary>
    /// Shows a data source whose updates the user paused.
    /// </summary>
    /// <remarks>
    /// Counts what the index holds, as a run which stops before it reads anything does, cf.
    /// DocumentRunProgress.FromStoredState. Of the status before, only the last sync stays: the rest
    /// belonged to a run which may never come.
    /// </remarks>
    /// <param name="dataSource">The data source.</param>
    /// <param name="indexedDocuments">How many documents the index holds.</param>
    /// <param name="storedFailures">The documents skipped for good, as the list of failures shows them.</param>
    /// <param name="lastStatus">The status before, if there was one.</param>
    /// <returns>The paused status.</returns>
    internal static DataSourceEmbeddingStatus CreatePausedStatus(IIndexedDataSource dataSource, int indexedDocuments, IReadOnlyList<DataSourceEmbeddingFailure> storedFailures, DataSourceEmbeddingStatus? lastStatus) => new(
        dataSource.Id,
        dataSource.Name,
        dataSource.Type,
        DataSourceEmbeddingState.PAUSED,
        indexedDocuments + storedFailures.Count,
        indexedDocuments,
        0,
        string.Empty,
        string.Empty,
        storedFailures,
        storedFailures.Count,
        LastSyncUtc: lastStatus?.LastSyncUtc,
        PauseReason: DataSourceUpdatesPause.BY_USER,
        PausedSinceUtc: dataSource.UpdatesPausedSinceUtc);
}