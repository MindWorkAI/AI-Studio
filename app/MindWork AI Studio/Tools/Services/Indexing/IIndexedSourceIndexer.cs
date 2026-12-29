using AIStudio.Settings;
using AIStudio.Tools.Databases.IndexStore;

namespace AIStudio.Tools.Services.Indexing;

/// <summary>
/// Indexes one kind of data source: knows how to find its documents and how to read them.
/// </summary>
/// <remarks>
/// Everything else is the same for every kind and stays out of here: the embedding service queues
/// the runs, prepares each one in an IndexedRunContext and reports the progress, and the context
/// embeds and stores the documents. A new kind of data source needs nothing but an indexer of its
/// own, and tables of its own for whatever it has to remember beyond its documents.
///
/// What an indexer does bring is how it notices that a data source changed. Files are watched by
/// the file system; a mail server announces some changes, and for the others, the indexer looks again
/// at an interval. Whether anything is tracked at all is not the indexer's to decide: the embedding
/// service starts and stops the tracking.
/// </remarks>
internal interface IIndexedSourceIndexer : IDisposable
{
    /// <summary>
    /// Whether this indexer reads the documents of a data source.
    /// </summary>
    /// <param name="dataSource">The data source.</param>
    /// <returns>True when this indexer is the one for it.</returns>
    public bool Supports(IDataSourceBase dataSource);

    /// <summary>
    /// How much work one run does at most, before it leaves the rest to another one.
    /// </summary>
    /// <remarks>
    /// All data sources share one queue, and only one run works at a time. A run which goes on for
    /// hours holds up every other data source for as long, a mailbox whose sync is due among them.
    /// So a run asks DocumentRunProgress.HasDoneItsShare before every document it is about to read,
    /// and pauses through DocumentRunProgress.PauseRunAsync once the answer is yes.
    ///
    /// Nothing fails when a run forgets to ask. The embedding service therefore writes a warning into
    /// the log when a run took more than twice its share without asking once.
    /// </remarks>
    public RunShare Share { get; }

    /// <summary>
    /// Works through the documents of the data source of a run, from finding them to completing the run.
    /// </summary>
    /// <remarks>
    /// A run stops after its share of the work, cf. Share, and leaves the rest to another one, so a
    /// data source which takes hours does not hold up all others for that long. Whether and when that
    /// run comes is the embedding service's to decide.
    /// </remarks>
    /// <param name="context">The prepared run, whose data source this indexer supports.</param>
    /// <param name="refreshMode">Why the run was started.</param>
    /// <param name="token">The cancellation token.</param>
    /// <returns>Whether another run has to carry on.</returns>
    public Task<IndexedRunOutcome> ProcessAsync(IndexedRunContext context, DataSourceEmbeddingRefreshMode refreshMode, CancellationToken token);

    /// <summary>
    /// Counts the documents the index holds of a data source, for a status which comes without a run.
    /// </summary>
    /// <remarks>
    /// E.g., while the user paused the updates of the data source: no run counts anything then, and
    /// preparing one would throw the stored index away, should the embedding settings have changed.
    /// Counts the documents the way a run of this kind does. The documents skipped for good are not
    /// counted, since the manifest holds them anyway.
    /// </remarks>
    /// <param name="indexStore">The index store.</param>
    /// <param name="dataSourceId">The id of the data source.</param>
    /// <param name="manifest">What the index store holds of the data source.</param>
    /// <param name="token">The cancellation token.</param>
    /// <returns>How many documents the index holds.</returns>
    public Task<int> CountStoredDocumentsAsync(IndexStoreClient indexStore, string dataSourceId, DataSourceEmbeddingManifest manifest, CancellationToken token);

    /// <summary>
    /// Describes the Git repositories which the index keeps on their branch, for a status which comes without a run.
    /// </summary>
    /// <remarks>
    /// E.g., while the user paused the updates of the data source, so the user still sees which
    /// branch the index holds of each repository. Lists nothing, cf. GitBranchBinding.DescribeStoredAsync.
    /// A kind of data source without Git repositories has none.
    /// </remarks>
    /// <param name="indexStore">The index store.</param>
    /// <param name="dataSource">The data source.</param>
    /// <param name="token">The cancellation token.</param>
    /// <returns>The repositories, or none.</returns>
    public Task<IReadOnlyList<DataSourceGitRepository>> DescribeStoredGitRepositoriesAsync(IndexStoreClient indexStore, IIndexedDataSource dataSource, CancellationToken token);

    /// <summary>
    /// Records that the user agreed to the removal a run of a data source held back, cf. IndexRemovalGuard.
    /// </summary>
    /// <remarks>
    /// The agreement holds for exactly the number the user read: should a run have come up with
    /// another one in the meantime, nothing is agreed to. Carrying the removal out is up to the next
    /// run, which the embedding service queues once this returns true.
    /// </remarks>
    /// <param name="indexStore">The index store.</param>
    /// <param name="dataSourceId">The id of the data source.</param>
    /// <param name="removalCount">How many documents the user agreed to remove from the index.</param>
    /// <param name="token">The cancellation token.</param>
    /// <returns>True when the agreement was recorded. False when no removal of this number is held back.</returns>
    public Task<bool> ApprovePendingRemovalAsync(IndexStoreClient indexStore, string dataSourceId, int removalCount, CancellationToken token);

    /// <summary>
    /// Keeps track of changes to the given data sources, and of nothing else.
    /// </summary>
    /// <remarks>
    /// Called whenever the configured data sources may have changed, always with all of those this
    /// indexer supports. A data source which was tracked before and is missing now is no longer
    /// tracked.
    /// </remarks>
    /// <param name="dataSources">The data sources to track.</param>
    /// <param name="requestRun">Asks the embedding service for a run of the data source with the given id.</param>
    /// <param name="reportUpToDate">Tells the embedding service that the index of the data source with the given id held everything at the given time, although no run looked. For a kind of data source whose status names the last sync, such as a mailbox.</param>
    public void TrackChanges(IReadOnlyCollection<IIndexedDataSource> dataSources, Func<string, DataSourceEmbeddingRefreshMode, Task> requestRun, Action<string, DateTimeOffset> reportUpToDate);

    /// <summary>
    /// Stops tracking changes to one data source, and drops what was about to be reported for it.
    /// </summary>
    /// <param name="dataSourceId">The id of the data source.</param>
    public void StopTracking(string dataSourceId);

    /// <summary>
    /// Stops tracking changes to any data source.
    /// </summary>
    public void StopTrackingAll();

    /// <summary>
    /// Whether a data source refused to be tracked, so that only a run notices its changes.
    /// </summary>
    /// <remarks>
    /// E.g., a folder on a network file system which reports no changes, such as a SharePoint site
    /// opened through WebDAV. The indexer asks such a data source no more on its own, since every
    /// queued data source calls TrackChanges. After StopTracking, the next TrackChanges asks it again.
    /// A kind of data source which tracks its changes by itself, such as a mailbox synced at an
    /// interval, never refuses.
    /// </remarks>
    /// <param name="dataSourceId">The id of the data source.</param>
    /// <returns>True when the indexer gave up tracking the data source.</returns>
    public bool CannotWatch(string dataSourceId);
}