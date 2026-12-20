using System.Collections.Concurrent;
using System.Diagnostics.CodeAnalysis;

using AIStudio.Provider;
using AIStudio.Settings;
using AIStudio.Settings.DataModel;
using AIStudio.Tools.Databases;
using AIStudio.Tools.Databases.IndexStore;
using AIStudio.Tools.Databases.VectorStore;
using AIStudio.Tools.Media;
using AIStudio.Tools.Pauses;
using AIStudio.Tools.PluginSystem;
using AIStudio.Tools.Security;
using AIStudio.Tools.Services.Indexing;

using static AIStudio.Tools.Services.Indexing.IndexingLogFormat;

namespace AIStudio.Tools.Services;

public sealed partial class DataSourceEmbeddingService(SettingsManager settingsManager, RustService rustService, DatabaseClientProvider databaseClientProvider,
    PromptInjectionGuardService guardService, MediaTranscriptionService mediaTranscriptionService, ThreadSafeRandom rng, ILogger<DataSourceEmbeddingService> logger) : BackgroundService, IMessageBusReceiver
{
    /// <summary>
    /// How long the re-index check waits for the index database before it gives up.
    /// </summary>
    /// <remarks>
    /// Asked while somebody waits for the data source selection to open, and possibly while a run
    /// writes to the same database.
    /// </remarks>
    private static readonly TimeSpan REINDEX_CHECK_TIMEOUT = TimeSpan.FromSeconds(2);

    /// <summary>
    /// How long the first run waits for the plugins to be loaded, cf. WaitForFirstPluginLoadAsync.
    /// </summary>
    /// <remarks>
    /// Every plugin may take ten seconds to load and ten more to start, and the configuration of an
    /// organization may have to be downloaded first. Should loading fail, the data sources are
    /// indexed all the same, with whatever the settings hold by then.
    /// </remarks>
    private static readonly TimeSpan FIRST_PLUGIN_LOAD_TIMEOUT = TimeSpan.FromMinutes(2);

    /// <summary>
    /// One indexer per kind of data source this service indexes.
    /// </summary>
    private readonly IReadOnlyList<IIndexedSourceIndexer> indexers = CreateIndexers(settingsManager, rustService, guardService, mediaTranscriptionService, logger);

    private readonly DataSourceRunQueue runQueue = new();

    /// <summary>
    /// Lets one run at a time embed, cf. ProcessDataSourceRunAsync.
    /// </summary>
    private readonly SemaphoreSlim runGate = new(1, 1);

    private readonly ConcurrentDictionary<string, DataSourceRunControl> activeRuns = new(StringComparer.OrdinalIgnoreCase);
    private readonly ConcurrentDictionary<string, DataSourceEmbeddingStatus> statuses = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>
    /// The pass of every data source whose last step left more to do, and of none else, cf. IndexingPass.
    /// </summary>
    private readonly ConcurrentDictionary<string, IndexingPass> passes = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>
    /// Guards the run signature of every active run, cf. DataSourceRunControl.RunSignature.
    /// </summary>
    private readonly Lock runSignatureLock = new();

    private int startupHashCheckStarted;
    private int startupHashCheckCompleted;

    private static string TB(string fallbackEN) => I18N.I.T(fallbackEN, typeof(DataSourceEmbeddingService).Namespace, nameof(DataSourceEmbeddingService));

    private static string TA(string fallbackEN) => I18N.I.TA(fallbackEN, typeof(DataSourceEmbeddingService).Namespace, nameof(DataSourceEmbeddingService));

    /// <summary>
    /// The pauses of the indexing, cf. PauseIndexingAsync.
    /// </summary>
    private readonly IndexingPauses pauses = new();

    /// <summary>
    /// The pause between two steps, cf. WaitForPauseBetweenStepsAsync.
    /// </summary>
    private readonly PauseBetweenSteps pauseBetweenSteps = new();

    /// <summary>
    /// An active run.
    /// </summary>
    /// <param name="TokenSource">Stops the run.</param>
    /// <param name="Completion">Completes once the run has ended.</param>
    /// <param name="RefreshMode">Why the run was asked for.</param>
    private sealed record DataSourceRunControl(CancellationTokenSource TokenSource, TaskCompletionSource<object?> Completion, DataSourceEmbeddingRefreshMode RefreshMode)
    {
        /// <summary>
        /// The embedding settings and the selection of documents the run works for, as GetRunSignature describes them.
        /// </summary>
        /// <remarks>
        /// Null until the run has resolved its embedding provider. Read and written under
        /// runSignatureLock only.
        /// </remarks>
        public DataSourceRunSignature? RunSignature { get; set; }
    }

    /// <summary>
    /// Creates one indexer per kind of data source, all of them cutting their text with the same chunker.
    /// </summary>
    private static IReadOnlyList<IIndexedSourceIndexer> CreateIndexers(SettingsManager settingsManager, RustService rustService, PromptInjectionGuardService guardService, MediaTranscriptionService mediaTranscriptionService, ILogger logger)
    {
        var textChunker = new TextChunker(rustService, logger);
        return
        [
            new FileSourceIndexer(settingsManager, rustService, mediaTranscriptionService, textChunker, logger),
            new MailboxIndexer(settingsManager, rustService, guardService, textChunker, logger),
        ];
    }

    public IReadOnlyList<DataSourceEmbeddingStatus> GetStatuses()
    {
        return this.statuses.Values
            .OrderBy(status => status.SortOrder)
            .ThenBy(status => status.DataSourceName, StringComparer.OrdinalIgnoreCase)
            .ToList();
    }

    public DataSourceEmbeddingOverview GetOverview()
    {
        return DataSourceEmbeddingOverview.Create(this.GetStatuses());
    }

    public Task QueueAllInternalDataSourcesAsync()
    {
        foreach (var dataSource in this.GetConfiguredIndexedSources())
            this.RetryRefusedWatcher(dataSource.Id);

        return this.QueueAllInternalDataSourcesAsync(true);
    }

    private Task QueueAllInternalDataSourcesAsync(bool queueAfterCurrentRun)
    {
        this.RefreshWatchers();

        var supportedDataSources = this.GetConfiguredIndexedSources();

        logger.LogInformation(
            "Queueing {DataSourceCount} supported internal data source(s) for background embedding hash checks. QueueAfterCurrentRun={QueueAfterCurrentRun}.",
            supportedDataSources.Count,
            queueAfterCurrentRun);

        var tasks = supportedDataSources.Select(dataSource => this.QueueDataSourceAsync(dataSource, queueAfterCurrentRun, DataSourceEmbeddingRefreshMode.HASH_CHECK));

        return Task.WhenAll(tasks);
    }

    public Task QueueAllInternalDataSourcesIfAutomaticRefreshAsync()
    {
        if (!settingsManager.ConfigurationData.App.DataSourceIndexing.AutomaticRefresh)
        {
            this.RefreshWatchers();
            return Task.CompletedTask;
        }

        logger.LogDebug("Automatic startup embedding hash check is handled by the background service. Ignoring duplicate startup queue request.");
        return Task.CompletedTask;
    }

    public void RefreshAutomaticWatchers()
    {
        if (!settingsManager.ConfigurationData.App.DataSourceIndexing.AutomaticRefresh)
        {
            Volatile.Write(ref this.startupHashCheckCompleted, 0);
            Interlocked.Exchange(ref this.startupHashCheckStarted, 0);
            this.RemoveAllWatchers();
            return;
        }

        if (Volatile.Read(ref this.startupHashCheckCompleted) == 0)
        {
            _ = Task.Run(async () =>
            {
                try
                {
                    await this.RunInitialDataSourceHashCheckAsync(CancellationToken.None);
                }
                catch (Exception exception)
                {
                    logger.LogWarning(exception, "Failed to run the initial data source hash check after automatic refresh was enabled.");
                }
            });
            return;
        }

        this.RefreshWatchers();
    }

    public bool CanRefreshDataSource(IDataSourceBase dataSource)
    {
        return this.IsSupportedIndexedSource(dataSource);
    }

    public bool CanRefreshDataSource(string dataSourceId)
    {
        return this.TryGetConfiguredIndexedSource(dataSourceId, out _);
    }

    /// <summary>
    /// Whether a mailbox's origin must stay as it is.
    /// </summary>
    /// <remarks>
    /// Locked as soon as the index holds anything: another server, account, or folder holds other
    /// mails, which makes it another data source. Local files and folders are not locked, since they
    /// may move, and the file indexer finds their documents again, cf. FileSourceIndexer.RelocateStoredFilesAsync.
    /// The embedding provider is never locked; DataSourceReindexWarning asks what changing it costs.
    ///
    /// Unclear counts as locked: an unavailable index database says nothing about what is stored.
    /// </remarks>
    /// <param name="dataSourceId">The mailbox to ask about.</param>
    /// <param name="token">The cancellation token.</param>
    /// <returns>True when the source must not be changed.</returns>
    public async Task<bool> ShouldLockMailboxOriginAsync(string dataSourceId, CancellationToken token = default)
    {
        var indexStore = await databaseClientProvider.GetIndexStoreAsync(token);
        if (!indexStore.IsAvailable)
        {
            logger.LogWarning("Locking the source of data source '{DataSourceId}' because the local RAG index database '{DatabaseName}' is unavailable.", dataSourceId, indexStore.Name);
            return true;
        }

        var indexState = await indexStore.GetDataSourceStateAsync(dataSourceId, token);
        return HasStoredIndexState(indexState);
    }

    /// <summary>
    /// Whether the index holds anything at all about a data source.
    /// </summary>
    /// <remarks>
    /// The row of the data source is the whole answer. Everything else the index stores about it --
    /// its documents, their chunks and the documents skipped for good -- hangs on that row and is
    /// deleted along with it, and the row itself is only ever written together with the embedding
    /// provider and the signature. Reading the documents as well, the way the manifest does, would
    /// add nothing but time, and a lot of it for a data source with a hundred thousand documents.
    ///
    /// A data source whose documents were all skipped for good therefore has index state as well,
    /// even though nothing was indexed of it.
    /// </remarks>
    /// <param name="indexState">What the index store holds about the data source as a whole, or null.</param>
    /// <returns>True when there is stored index state.</returns>
    private static bool HasStoredIndexState(DataSourceIndexState? indexState) => indexState is not null;

    /// <summary>
    /// Picks the data sources which already hold something in the index.
    /// </summary>
    /// <remarks>
    /// Asked before a setting is saved which would throw those indexes away, so the question can be
    /// put to the user with the names in it. Anything unclear counts as holding something — the
    /// opposite of IsAwaitingReindexAsync, and for the opposite reason: there, a wrongly greyed-out
    /// row would stay wrong for good, while a question asked once too often costs a click, and one
    /// skipped costs whatever a cloud provider charges for embedding everything again.
    /// </remarks>
    /// <param name="dataSources">The data sources to ask about.</param>
    /// <param name="token">The cancellation token.</param>
    /// <returns>Those of them which have stored index state.</returns>
    public async Task<IReadOnlyList<IDataSourceBase>> GetDataSourcesWithStoredIndexAsync(IReadOnlyCollection<IDataSourceBase> dataSources, CancellationToken token = default)
    {
        //
        // Filtering first also keeps the index database from being created while local RAG is off:
        // asking for the store runs its migrations on the first call, which must not happen because
        // somebody opened a dialog.
        //
        var candidates = dataSources.Where(this.IsSupportedIndexedSource).ToList();
        if (candidates.Count == 0)
            return [];

        try
        {
            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(token);
            timeout.CancelAfter(REINDEX_CHECK_TIMEOUT);

            var indexStore = await databaseClientProvider.GetIndexStoreAsync(timeout.Token);
            if (!indexStore.IsAvailable)
            {
                logger.LogWarning("Could not tell which data sources hold a stored index because the local RAG index database '{DatabaseName}' is unavailable. Treating all {DataSourceCount} of them as affected.", indexStore.Name, candidates.Count);
                return candidates;
            }

            var affected = new List<IDataSourceBase>(candidates.Count);
            foreach (var dataSource in candidates)
            {
                var indexState = await indexStore.GetDataSourceStateAsync(dataSource.Id, timeout.Token);
                if (HasStoredIndexState(indexState))
                    affected.Add(dataSource);
            }

            return affected;
        }
        catch (Exception exception)
        {
            logger.LogWarning(exception, "Could not tell which of {DataSourceCount} data source(s) hold a stored index. Treating all of them as affected.", candidates.Count);
            return candidates;
        }
    }

    /// <summary>
    /// Whether a data source cannot answer a search right now because its index has to be built anew.
    /// </summary>
    /// <remarks>
    /// Says nothing about a data source which is only catching up with a handful of changed files:
    /// everything indexed before is still there and still searchable. What this catches is the case
    /// where the whole index was thrown away, or is about to be, because the embedding configuration
    /// changed under it. Between discarding the old vectors and finishing the new ones, the data
    /// source looks perfectly fine and finds nothing.
    ///
    /// Two things are asked, in this order. The stored signature tells whether the vectors still
    /// belong to the current configuration; it is written back right after the reset, so on its own
    /// it would call a rebuild in progress finished. The stored hash of the data source closes that
    /// gap: it survives an ordinary run but not a reset, so an empty one means no run has completed
    /// since the index was discarded.
    ///
    /// Anything unclear counts as not waiting. Whoever asks does so to grey out a row, and a data
    /// source wrongly greyed out for good is worse than one which turns out to have nothing to say.
    /// </remarks>
    /// <param name="dataSource">The data source to ask about.</param>
    /// <param name="token">The cancellation token.</param>
    /// <returns>True when the data source is waiting for its index to be rebuilt.</returns>
    public async Task<bool> IsAwaitingReindexAsync(IDataSourceBase dataSource, CancellationToken token = default)
    {
        //
        // This guard also keeps the index database out of the picture while local RAG is switched
        // off: asking for the store creates the database and runs its migrations on the first call,
        // which must not happen because somebody opened the data source selection.
        //
        if (!this.IsSupportedIndexedSource(dataSource))
            return false;

        if (!this.TryResolveEmbeddingProvider(dataSource, out var embeddingProvider))
            return false;

        try
        {
            //
            // A timeout of its own: this runs while the user waits for a popover to open, and the
            // embedding service may be writing to the same database at the time.
            //
            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(token);
            timeout.CancelAfter(REINDEX_CHECK_TIMEOUT);

            var indexStore = await databaseClientProvider.GetIndexStoreAsync(timeout.Token);
            if (!indexStore.IsAvailable)
                return false;

            var indexState = await indexStore.GetDataSourceStateAsync(dataSource.Id, timeout.Token);
            var chunkingOptions = GetChunkingOptions(dataSource, embeddingProvider);
            var embeddingSignature = BuildEmbeddingSignature(dataSource, embeddingProvider, chunkingOptions);
            var runState = this.statuses.TryGetValue(dataSource.Id, out var status) ? status.State : (DataSourceEmbeddingState?)null;

            return IsIndexAwaitingRebuild(indexState, embeddingSignature, runState);
        }
        catch (Exception exception)
        {
            logger.LogWarning(exception, "Could not tell whether data source '{DataSourceName}' ({DataSourceId}) is waiting for a re-index. Treating it as usable.", dataSource.Name, dataSource.Id);
            return false;
        }
    }

    /// <summary>
    /// Decides from the stored index state alone whether a data source has to be indexed anew.
    /// </summary>
    /// <remarks>
    /// Kept apart from reading the database so the decision itself can be pinned down in a test.
    /// The order of the three questions is what makes it correct, see IsAwaitingReindexAsync.
    /// </remarks>
    /// <param name="indexState">What the index holds about the data source, or null when it holds nothing.</param>
    /// <param name="currentEmbeddingSignature">The signature the current embedding configuration produces.</param>
    /// <param name="runState">The state of this data source's last or current run, when one is known.</param>
    /// <returns>True when the data source is waiting for its index to be rebuilt.</returns>
    internal static bool IsIndexAwaitingRebuild(DataSourceIndexState? indexState, string currentEmbeddingSignature, DataSourceEmbeddingState? runState)
    {
        // Nothing stored at all: this data source has never been indexed, so there is nothing to
        // search in it yet.
        if (indexState is null)
            return true;

        //
        // The stored vectors belong to another embedding configuration. The next run throws them
        // away, unless the current embedding provider computes the same vectors, cf.
        // EmbeddingEquivalenceCheck. Until a run checked that, a question would get its vector from
        // a provider nobody compared with the index yet, so they are of no use before either.
        //
        if (!string.Equals(indexState.EmbeddingSignature, currentEmbeddingSignature, StringComparison.Ordinal))
            return true;

        // A run has worked through the whole data source since the index was last discarded.
        if (!string.IsNullOrWhiteSpace(indexState.SourceHash))
            return false;

        //
        // The index was discarded and nothing has finished since. A failed run is the exception:
        // whatever it managed to index is searchable, and the embeddings page already names the
        // problem, so there is nothing to be gained from locking the row as well.
        //
        return runState is not DataSourceEmbeddingState.FAILED;
    }

    /// <summary>
    /// Whether a data source cannot be searched because its vector store cannot be read anymore, or is missing.
    /// </summary>
    /// <remarks>
    /// Unlike the re-index check above, this reads no database at all: the state comes from the run
    /// or the search which ran into the unreadable or missing store, and is kept in memory only. That it does
    /// not survive a restart is deliberate. The very same store may well open on the next start,
    /// and a mark written to disk would then be wrong with nobody noticing. Until something touches
    /// the store again, the data source counts as usable, and a failing search says so on its own.
    /// </remarks>
    /// <param name="dataSource">The data source to ask about.</param>
    /// <returns>True when the data source waits for the user to have its index rebuilt.</returns>
    public bool NeedsIndexRepair(IDataSourceBase dataSource) =>
        this.statuses.TryGetValue(dataSource.Id, out var status) &&
        status is { State: DataSourceEmbeddingState.FAILED, VectorStoreUnreadable: true };

    public Task QueueDataSourceAsync(IDataSourceBase dataSource)
    {
        this.RetryRefusedWatcher(dataSource.Id);
        return this.QueueDataSourceAsync(dataSource, true, DataSourceEmbeddingRefreshMode.HASH_CHECK);
    }

    public Task QueueDataSourceAsync(string dataSourceId)
    {
        return this.TryGetConfiguredIndexedSource(dataSourceId, out var dataSource)
            ? this.QueueDataSourceAsync(dataSource)
            : Task.CompletedTask;
    }

    public Task RetryDataSourceAsync(string dataSourceId)
    {
        if (!this.TryGetConfiguredIndexedSource(dataSourceId, out var dataSource))
            return Task.CompletedTask;

        this.RetryRefusedWatcher(dataSourceId);
        return this.QueueDataSourceAsync(dataSource, true, DataSourceEmbeddingRefreshMode.MANUAL_RETRY);
    }

    /// <summary>
    /// Syncs a mailbox soon, because a tool is about to read what may have changed on its server since the last sync.
    /// </summary>
    /// <remarks>
    /// Runs like a sync at the interval: only while the user lets the data sources refresh on their
    /// own, and never despite a refused sign-in. A sync which is running already gets one follow-up,
    /// since it may have looked at the folder in question before the change. One which is queued
    /// already stays the only one.
    /// </remarks>
    /// <param name="mailboxId">The id of the mailbox.</param>
    /// <returns>True when a sync is on its way; false when the user switched the automatic refresh off, the mailbox is not configured, its updates are paused, or it waits for the user to sign in again.</returns>
    public async Task<bool> RequestMailboxSyncAsync(string mailboxId)
    {
        if (!settingsManager.ConfigurationData.App.DataSourceIndexing.AutomaticRefresh)
            return false;

        if (!this.TryGetConfiguredIndexedSource(mailboxId, out var dataSource) || dataSource is not DataSourceMailbox || !this.IsSupportedIndexedSource(dataSource))
            return false;

        if (dataSource.AreUpdatesPaused)
            return false;

        if (this.statuses.TryGetValue(mailboxId, out var status) && IsWaitingForSignIn(status))
            return false;

        await this.QueueDataSourceAsync(dataSource, true, DataSourceEmbeddingRefreshMode.TOOL_REQUEST);
        return true;
    }

    private async Task QueueDataSourceAsync(IDataSourceBase dataSource, bool queueAfterCurrentRun, DataSourceEmbeddingRefreshMode refreshMode)
    {
        if (!this.IsSupportedIndexedSource(dataSource))
            return;

        //
        // Whoever asks, a data source whose updates the user paused gets no run. The settings tell,
        // not the data source passed along, which may be a copy from before the user paused or
        // resumed the updates:
        //
        if (this.TryGetConfiguredIndexedSource(dataSource.Id, out var configuredDataSource) && configuredDataSource.AreUpdatesPaused)
        {
            await this.HoldPausedDataSourceAsync(configuredDataSource, refreshMode);
            return;
        }

        this.RefreshWatchers();
        logger.LogDebug("Refreshed watcher state for data source '{DataSourceName}' ({DataSourceId}).", dataSource.Name, dataSource.Id);

        var queueRequestResult = this.runQueue.TryReserve(dataSource.Id, queueAfterCurrentRun, refreshMode);

        //
        // Every change of the embedding settings ends up here, whichever dialog made it. A run
        // started before would carry on with the old settings, possibly for hours, only for the
        // next run to throw its work away. It stops after the reservation, so the run which
        // starts over with the new settings is certain before the old one ends.
        //
        this.CancelOutdatedDataSourceRun(dataSource.Id);

        switch (queueRequestResult)
        {
            case DataSourceQueueRequestResult.ALREADY_QUEUED:
                logger.LogDebug("Data source '{DataSourceName}' ({DataSourceId}) is already queued for background embeddings. Merged the queue request into the queued run. RefreshMode={RefreshMode}.", dataSource.Name, dataSource.Id, refreshMode);
                return;

            case DataSourceQueueRequestResult.RUNNING:
                logger.LogDebug("Data source '{DataSourceName}' ({DataSourceId}) is already being embedded. The queue request adds no further follow-up embedding run. RefreshMode={RefreshMode}.", dataSource.Name, dataSource.Id, refreshMode);
                return;

            case DataSourceQueueRequestResult.RUNNING_MARKED_PENDING:
                logger.LogDebug("Data source '{DataSourceName}' ({DataSourceId}) is already being embedded. Scheduled one follow-up embedding run.", dataSource.Name, dataSource.Id);
                return;
        }

        var lane = this.GetQueueLane(dataSource.Id);
        logger.LogInformation(
            "Queueing data source '{DataSourceName}' ({DataSourceId}) for background embedding hash check. RefreshMode={RefreshMode}, Lane={Lane}.",
            dataSource.Name,
            dataSource.Id,
            refreshMode,
            lane);
        if (!this.statuses.TryGetValue(dataSource.Id, out var currentStatus) || currentStatus.State is not DataSourceEmbeddingState.RUNNING)
            this.UpsertStatus(this.GetQueuedStatus(dataSource));

        logger.LogDebug("Upserting status for data source '{DataSourceName}' ({DataSourceId}).", dataSource.Name, dataSource.Id);
        await this.runQueue.EnqueueAsync(dataSource.Id, lane);
        logger.LogDebug("Queued data source '{DataSourceName}' ({DataSourceId}).", dataSource.Name, dataSource.Id);
    }

    public async Task RemoveDataSourceAsync(IDataSourceBase dataSource)
    {
        if (!this.IsSupportedIndexedSource(dataSource))
            return;

        this.RemoveWatcher(dataSource.Id);
        var activeRun = this.CancelActiveDataSourceRun(dataSource, "it was deleted");
        this.runQueue.Clear(dataSource.Id);
        this.statuses.TryRemove(dataSource.Id, out _);
        if (activeRun is not null)
        {
            logger.LogInformation(
                "Waiting for the active embedding run for deleted data source '{DataSourceName}' ({DataSourceId}) to stop before deleting persisted embeddings.",
                dataSource.Name,
                dataSource.Id);
            await activeRun.Completion.Task;
        }

        // A backup copies the stores during a pause, and the copies would no longer fit together:
        await this.pauses.WaitWhilePausedAsync(CancellationToken.None);

        this.statuses.TryRemove(dataSource.Id, out _);
        await this.ResetPersistedStateAsync(dataSource.Id, null, null, CancellationToken.None);
        this.DeleteMediaTranscripts(dataSource);
        this.statuses.TryRemove(dataSource.Id, out _);
        PublishStatusChanged();
    }

    /// <summary>
    /// Deletes the transcripts of the audio and video files of a data source which the user removed.
    /// </summary>
    /// <remarks>
    /// Only the removal of a data source does this. A reset for new embedding settings keeps them,
    /// cf. ResetPersistedStateAsync: they are still valid, and the new index would otherwise pay
    /// for every recording once more.
    /// </remarks>
    /// <param name="dataSource">The removed data source.</param>
    private void DeleteMediaTranscripts(IDataSourceBase dataSource)
    {
        if (dataSource is not (DataSourceLocalDirectory or DataSourceLocalFile))
            return;

        try
        {
            DataSourceTranscriptStore.TryForDataSource(dataSource.Id)?.DeleteAll();
        }
        catch (Exception exception)
        {
            logger.LogWarning(exception, "Could not remove the transcripts of the deleted data source '{DataSourceName}' ({DataSourceId}).", dataSource.Name, dataSource.Id);
        }
    }

    public override Task StartAsync(CancellationToken cancellationToken)
    {
        //
        // Changes to the embedding settings which do not pass through the queue, cf. ProcessMessage.
        // We listen for them while the app starts: since .NET 10, ExecuteAsync runs as a task of its
        // own from its very first line, and a message sent before that task got its turn would go
        // unnoticed.
        //
        MessageBus.INSTANCE.RegisterComponent(this);
        this.ApplyFilters([], [Event.PLUGINS_RELOADED, Event.CONFIGURATION_CHANGED]);

        return base.StartAsync(cancellationToken);
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        await this.WaitForInitialSettingsAndBootstrapAsync(stoppingToken);

        while (!stoppingToken.IsCancellationRequested)
        {
            var runRequest = await this.runQueue.DequeueAsync(stoppingToken);

            try
            {
                await this.RunDataSourceAsync(runRequest.DataSourceId, runRequest.RefreshMode, stoppingToken);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                break;
            }
        }
    }

    /// <summary>
    /// Runs a data source which the queue marked as running, and queues its follow-up run afterward.
    /// </summary>
    /// <remarks>
    /// The one bracket around every run, whether it came out of the queue or from the startup check.
    /// Whoever calls this has marked the run as running, cf. DataSourceRunQueue.DequeueAsync and
    /// TryBeginRun. That is what turns every request during the run into exactly one follow-up run,
    /// the next step of a data source which did its share of the work among them. It also shows the
    /// data source as queued again once the run ends, instead of leaving it on running.
    /// </remarks>
    /// <param name="dataSourceId">The id of the data source.</param>
    /// <param name="refreshMode">Why the run was asked for.</param>
    /// <param name="token">The cancellation token.</param>
    private async Task RunDataSourceAsync(string dataSourceId, DataSourceEmbeddingRefreshMode refreshMode, CancellationToken token)
    {
        IIndexedDataSource? dataSource = null;

        try
        {
            if (!this.TryGetConfiguredIndexedSource(dataSourceId, out dataSource))
            {
                // Deleted, or no longer indexed since a preview was switched off. Its pass would lead nowhere:
                this.passes.TryRemove(dataSourceId, out _);
                return;
            }

            await this.ProcessDataSourceRunAsync(dataSource, refreshMode, token);
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested)
        {
            throw;
        }
        catch (VectorStoreUnreadableException exception) when (dataSource is not null)
        {
            //
            // Nothing is deleted and nothing is rebuilt here. The data source says what is
            // wrong with it, stays out of the selection while it says so, and waits for the
            // user to ask for the repair.
            //
            logger.LogError(
                exception,
                "The vector store of data source '{DataSourceName}' ({DataSourceId}) cannot be read. The data source is waiting for a repair.",
                dataSource.Name,
                dataSource.Id);
            this.UpsertStatus(this.GetUnreadableVectorStoreStatus(dataSource));
        }
        catch (Exception exception)
        {
            if (dataSource is null)
            {
                logger.LogError(exception, "Background embedding failed for data source '{DataSourceId}'. RefreshMode={RefreshMode}.", dataSourceId, refreshMode);
            }
            else
            {
                logger.LogError(exception, "Background embedding failed for data source '{DataSourceName}' ({DataSourceId}). RefreshMode={RefreshMode}.", dataSource.Name, dataSource.Id, refreshMode);
                this.UpsertStatus(this.GetFallbackStatus(dataSource, string.Format(TA("The data source '{0}' could not be processed. The log file holds the details."), dataSource.Name)));
            }
        }
        finally
        {
            await this.QueuePendingDataSourceRunAsync(dataSourceId, token);
        }
    }

    public override async Task StopAsync(CancellationToken cancellationToken)
    {
        MessageBus.INSTANCE.Unregister(this);
        await base.StopAsync(cancellationToken);
    }

    public override void Dispose()
    {
        this.DisposeWatchers();
        base.Dispose();
        this.runGate.Dispose();
    }

    private async Task ProcessDataSourceRunAsync(IDataSourceBase requestedDataSource, DataSourceEmbeddingRefreshMode refreshMode, CancellationToken parentToken)
    {
        if (!this.TryGetConfiguredIndexedSource(requestedDataSource.Id, out var dataSource))
        {
            logger.LogDebug(
                "Skipping embedding run for data source '{DataSourceName}' ({DataSourceId}) because it is no longer configured. RefreshMode={RefreshMode}.",
                requestedDataSource.Name,
                requestedDataSource.Id,
                refreshMode);
            return;
        }

        //
        // Paused after its run was queued, or by the time the startup check came to it. Afterward,
        // the data source shows as paused, cf. QueuePendingDataSourceRunAsync:
        //
        if (dataSource.AreUpdatesPaused)
        {
            logger.LogDebug(
                "Skipping embedding run for data source '{DataSourceName}' ({DataSourceId}) because its updates are paused. RefreshMode={RefreshMode}.",
                dataSource.Name,
                dataSource.Id,
                refreshMode);
            return;
        }

        var runTokenSource = CancellationTokenSource.CreateLinkedTokenSource(parentToken);
        var runControl = new DataSourceRunControl(
            runTokenSource,
            new TaskCompletionSource<object?>(TaskCreationOptions.RunContinuationsAsynchronously),
            refreshMode);

        if (!this.activeRuns.TryAdd(dataSource.Id, runControl))
        {
            runTokenSource.Dispose();
            logger.LogDebug(
                "Data source '{DataSourceName}' ({DataSourceId}) already has an active embedding run. Skipping duplicate process request. RefreshMode={RefreshMode}.",
                dataSource.Name,
                dataSource.Id,
                refreshMode);
            return;
        }

        try
        {
            //
            // One run at a time, whichever way it started: the startup check goes on next to the
            // queue once the automatic refresh is switched on while the app runs. The wait counts as
            // part of the run, so deleting or repairing the data source ends the wait as well,
            // instead of waiting for the run before it to finish first. A paused indexing holds
            // every run back in front of the gate, cf. PauseIndexingAsync. Behind the gate, the run
            // keeps its distance to the step before, cf. WaitForPauseBetweenStepsAsync:
            //
            await this.pauses.WaitWhilePausedAsync(runTokenSource.Token);
            await this.runGate.WaitAsync(runTokenSource.Token);
            try
            {
                await this.WaitForPauseBetweenStepsAsync(dataSource, refreshMode, runTokenSource.Token);

                //
                // Waiting may have taken minutes, while the user could change the data source. The
                // run has resolved nothing yet, so it starts with the data source as it is now,
                // instead of finding itself outdated once it records its signature:
                //
                if (!this.TryGetConfiguredIndexedSource(dataSource.Id, out var currentDataSource))
                {
                    logger.LogDebug(
                        "Skipping embedding run for data source '{DataSourceName}' ({DataSourceId}) because it is no longer configured. RefreshMode={RefreshMode}.",
                        dataSource.Name,
                        dataSource.Id,
                        refreshMode);
                    return;
                }

                if (currentDataSource.AreUpdatesPaused)
                {
                    logger.LogDebug(
                        "Skipping embedding run for data source '{DataSourceName}' ({DataSourceId}) because its updates were paused while it waited. RefreshMode={RefreshMode}.",
                        dataSource.Name,
                        dataSource.Id,
                        refreshMode);
                    return;
                }

                await this.ProcessDataSourceAsync(currentDataSource, refreshMode, runControl, runTokenSource.Token);
            }
            finally
            {
                this.runGate.Release();
            }
        }
        catch (OperationCanceledException) when (!parentToken.IsCancellationRequested && runTokenSource.IsCancellationRequested)
        {
            logger.LogInformation(
                "Stopped background embeddings for data source '{DataSourceName}' ({DataSourceId}) because the data source was removed or canceled, its updates were paused, or its embedding settings changed. RefreshMode={RefreshMode}.",
                dataSource.Name,
                dataSource.Id,
                refreshMode);

            //
            // A data source which is still there has its next run asked for already, which starts
            // over with the current settings, in a pass of its own. Its row says so instead of
            // showing this run as running. A paused one shows as paused instead, once the run is
            // over, cf. QueuePendingDataSourceRunAsync.
            //
            this.passes.TryRemove(dataSource.Id, out _);
            if (this.TryGetConfiguredIndexedSource(dataSource.Id, out var configuredDataSource) && !configuredDataSource.AreUpdatesPaused)
                this.UpsertStatus(this.GetQueuedStatus(configuredDataSource));
        }
        finally
        {
            this.activeRuns.TryRemove(dataSource.Id, out _);
            runControl.Completion.TrySetResult(null);
            runTokenSource.Dispose();
        }
    }

    /// <summary>
    /// Waits for what is left of the pause between the last step and the run which is about to start, cf. PauseBetweenSteps.
    /// </summary>
    /// <remarks>
    /// The pause spares an embedding server which many people share, so it holds whichever data
    /// source comes next, the same one included. It is waited for behind the run gate: only one run
    /// waits, and its token ends the wait, when the app shuts down, when the data source is deleted
    /// or repaired, or when a backup pauses the indexing. Meanwhile, the data source shows as queued,
    /// since nothing published a status for this run yet, and every other request is queued as usual.
    /// </remarks>
    /// <param name="dataSource">The data source of the run, for the log.</param>
    /// <param name="refreshMode">Why the run was asked for, for the log.</param>
    /// <param name="token">The token of the run.</param>
    private async Task WaitForPauseBetweenStepsAsync(IIndexedDataSource dataSource, DataSourceEmbeddingRefreshMode refreshMode, CancellationToken token)
    {
        var range = settingsManager.ConfigurationData.App.DataSourceIndexing.EffectivePauseRange;
        var pause = this.pauseBetweenSteps.GetPauseBeforeNextStep(DateTimeOffset.UtcNow, range, rng);
        if (pause.Remaining <= TimeSpan.Zero)
            return;

        logger.LogInformation(
            "Pausing {PauseSeconds:F0} seconds between two indexing steps. Data source '{DataSourceName}' ({DataSourceId}) starts in {RemainingSeconds:F0} seconds. RefreshMode={RefreshMode}.",
            pause.Pause.TotalSeconds,
            dataSource.Name,
            dataSource.Id,
            pause.Remaining.TotalSeconds,
            refreshMode);

        await Task.Delay(pause.Remaining, token);
    }

    /// <summary>
    /// Works out everything an indexing run needs, before anything is read from the data source.
    /// </summary>
    /// <remarks>
    /// The same for every kind of data source: both stores have to be there, the embedding provider
    /// has to exist and meet the confidence level the data source asks for, and the stored manifest
    /// has to belong to the current embedding configuration -- otherwise it is discarded here. When
    /// any of this fails, the status of the data source says why, and there is no run.
    /// </remarks>
    /// <param name="dataSource">The data source to index.</param>
    /// <param name="refreshMode">Why the run was started, for the log.</param>
    /// <param name="share">How much work the run does at most, as its kind of data source says.</param>
    /// <param name="runControl">The run, which records the embedding settings it works for.</param>
    /// <param name="promptInjectionScope">The run as one action of the prompt injection filter.</param>
    /// <param name="token">The cancellation token.</param>
    /// <returns>The context of the run, or null when there is no run.</returns>
    private async Task<IndexedRunContext?> PrepareIndexedRunAsync(IIndexedDataSource dataSource, DataSourceEmbeddingRefreshMode refreshMode, RunShare share, DataSourceRunControl runControl, PromptInjectionReportingScope promptInjectionScope, CancellationToken token)
    {
        logger.LogInformation(
            "Starting background embedding hash check for data source '{DataSourceName}' ({DataSourceId}). RefreshMode={RefreshMode}.",
            dataSource.Name,
            dataSource.Id,
            refreshMode);
        token.ThrowIfCancellationRequested();

        var vectorStore = await databaseClientProvider.GetVectorStoreAsync(token);
        var indexStore = await databaseClientProvider.GetIndexStoreAsync(token);
        token.ThrowIfCancellationRequested();

        if (!vectorStore.IsAvailable)
        {
            logger.LogWarning(
                "Skipping background embeddings for data source '{DataSourceName}' ({DataSourceId}) because the database client '{DatabaseName}' is unavailable.",
                dataSource.Name,
                dataSource.Id,
                vectorStore.Name);
            token.ThrowIfCancellationRequested();
            this.UpsertStatus(this.GetFallbackStatus(dataSource, TB("The vector database is not available.")));
            return null;
        }

        if (!indexStore.IsAvailable)
        {
            logger.LogWarning(
                "Skipping background embeddings for data source '{DataSourceName}' ({DataSourceId}) because the database client '{DatabaseName}' is unavailable.",
                dataSource.Name,
                dataSource.Id,
                indexStore.Name);
            token.ThrowIfCancellationRequested();
            this.UpsertStatus(this.GetFallbackStatus(dataSource, TB("The local RAG index database is not available.")));
            return null;
        }

        var collectionName = DataSourceEmbeddingNames.GetCollectionName(dataSource.Id);
        var persistedState = await indexStore.GetDataSourceStateAsync(dataSource.Id, token);
        if (persistedState is { VectorSize: > 0 })
        {
            //
            // The index database knows what was indexed, but the vectors are gone, e.g. because the
            // folder of the vector database was deleted, or restored from another backup than the
            // index database. Rebuilding sends every document to the embedding provider once more,
            // which costs money and hours, so it is for the user to decide, cf. RepairDataSourceAsync.
            // Until then, the data source stays out of every search.
            //
            if (!await vectorStore.VectorStoreExists(collectionName, token))
            {
                logger.LogWarning(
                    "Vector store '{CollectionName}' for data source '{DataSourceName}' ({DataSourceId}) is missing although persisted embedding state exists. The data source is waiting for a repair.",
                    collectionName,
                    dataSource.Name,
                    dataSource.Id);
                token.ThrowIfCancellationRequested();
                this.UpsertStatus(this.GetMissingVectorStoreStatus(dataSource));
                return null;
            }

            // Opens the store, so one which cannot be read shows up before the run starts:
            await vectorStore.EnsureVectorStoreExists(collectionName, dataSource.Name, persistedState.VectorSize, token);
        }

        if (!this.TryResolveEmbeddingProvider(dataSource, out var embeddingProvider))
        {
            token.ThrowIfCancellationRequested();
            this.UpsertStatus(this.GetFallbackStatus(dataSource, DataSourceEmbeddingProviders.IsProhibited(settingsManager, dataSource)
                ? TA("The use of the embedding provider of this data source has been prohibited by your organization. Please select a different embedding provider in the settings of the data source.")
                : TA("The selected embedding provider is not available. Please check it in the settings.")));
            return null;
        }

        if (!AllowsEmbedding(dataSource, embeddingProvider.GetConfidenceLevel(settingsManager)))
        {
            var errorMessage = dataSource is DataSourceMailbox && !dataSource.ConfidenceLevel.IsAllowedMailboxConfidence
                ? TA("The mailbox has no valid confidence level, so no provider may read it. Please choose one in the settings of the mailbox.")
                : string.Format(TB("The selected embedding provider is not allowed to index this data source. The data source asks for the confidence level '{0}', while the embedding provider has '{1}'."), dataSource.ConfidenceLevel.Name, embeddingProvider.GetConfidenceLevel(settingsManager).Name);
            logger.LogWarning(
                "Skipping background embeddings for data source '{DataSourceName}' ({DataSourceId}) because embedding provider '{EmbeddingProviderName}' ({EmbeddingProviderId}) does not meet the required confidence. RequiredConfidence={RequiredConfidence}, EmbeddingProviderConfidence={EmbeddingProviderConfidence}.",
                dataSource.Name,
                dataSource.Id,
                embeddingProvider.Name,
                embeddingProvider.Id,
                dataSource.ConfidenceLevel.Name,
                embeddingProvider.GetConfidenceLevel(settingsManager).Name);

            token.ThrowIfCancellationRequested();
            this.UpsertStatus(this.GetFallbackStatus(dataSource, errorMessage));
            return null;
        }

        logger.LogInformation(
            "Using embedding provider '{EmbeddingProviderId}' with model '{EmbeddingModelId}' for data source '{DataSourceName}' ({DataSourceId}).",
            embeddingProvider.Id,
            embeddingProvider.Model.Id,
            dataSource.Name,
            dataSource.Id);

        //
        // From here on, a change of the embedding settings or of the documents the data source
        // selects stops this run, cf. CancelOutdatedDataSourceRun. The provider passed the
        // confidence check above, so this is the run signature as well. Both parts come from the
        // data source this run works with, not from the one stored now.
        //
        var embeddingSignature = BuildEmbeddingSignature(dataSource, embeddingProvider);
        var runSignature = new DataSourceRunSignature(embeddingSignature, BuildSelectionSignature(dataSource));
        lock (this.runSignatureLock)
            runControl.RunSignature = runSignature;

        //
        // A change which arrived while this run was still waiting for the databases found no
        // signature to compare against, so nothing stopped it. Yet this run may have started from
        // the data source as it was before the change. Recording above and the check in
        // CancelOutdatedDataSourceRun take the same lock, so either that check saw the signature
        // and stopped the run, or this check sees the change. Checked before the manifest, which
        // would otherwise throw the stored index away for settings which no longer apply.
        //
        if (IsRunOutdated(runSignature, this.GetCurrentRunSignature(dataSource.Id)))
        {
            await this.StopOutdatedDataSourceRunAsync(dataSource.Id);
            token.ThrowIfCancellationRequested();
        }

        var provider = embeddingProvider.CreateProvider();
        var manifest = await this.EnsureCompatibleManifestAsync(dataSource, embeddingProvider, provider, embeddingSignature, collectionName, vectorStore, indexStore, token);
        token.ThrowIfCancellationRequested();
        if (manifest is null)
            return null;

        //
        // Only now, with the run signature recorded and checked, and with whatever an outdated
        // manifest threw away: a pass belongs to the embedding settings and the selection it began with.
        //
        var lastPass = this.passes.GetValueOrDefault(dataSource.Id);
        var pass = IndexingPass.ContinueOrBegin(lastPass, refreshMode, runSignature);
        this.passes[dataSource.Id] = pass;
        if (pass == lastPass)
            logger.LogInformation(
                "Carrying on the indexing pass of data source '{DataSourceName}' ({DataSourceId}). FailedEarlierInPass={FailedEarlierInPass}, RefreshMode={RefreshMode}.",
                dataSource.Name,
                dataSource.Id,
                pass.FailedDocumentCount,
                refreshMode);

        return new IndexedRunContext(dataSource, embeddingProvider, provider, vectorStore, indexStore, manifest, share, pass, promptInjectionScope, settingsManager, this.UpsertStatus, logger);
    }

    private async Task ProcessDataSourceAsync(IIndexedDataSource dataSource, DataSourceEmbeddingRefreshMode refreshMode, DataSourceRunControl runControl, CancellationToken token)
    {
        if (!this.TryGetIndexer(dataSource, out var indexer))
        {
            logger.LogWarning(
                "Skipping background embeddings for data source '{DataSourceName}' ({DataSourceId}) because no indexer reads this kind of data source.",
                dataSource.Name,
                dataSource.Id);
            return;
        }

        var outcome = IndexedRunOutcome.DONE;
        IndexedRunContext? context = null;
        try
        {
            //
            // Everything the prompt injection filter removes from the documents of this run is
            // reported once, when the run is over. A step over a few thousand documents which
            // removes something in forty of them is one thing that happened to the user, not forty.
            //
            await using var promptInjectionScope = guardService.BeginAction();
            context = await this.PrepareIndexedRunAsync(dataSource, refreshMode, indexer.Share, runControl, promptInjectionScope, token);
            if (context is null)
                return;

            var runStartedUtc = DateTimeOffset.UtcNow;
            outcome = await indexer.ProcessAsync(context, refreshMode, token);

            //
            // A kind of data source which never asks whether its run did its share holds up every
            // other data source for as long as the run takes, and nothing fails to point that out:
            //
            var runDuration = DateTimeOffset.UtcNow - runStartedUtc;
            if (context.ShareStartedUtc is null && runDuration > context.Share.MaxDuration * 2)
                logger.LogWarning(
                    "The run of data source '{DataSourceName}' ({DataSourceId}) took {RunMinutes:F0} minutes without asking once whether it did its share of {ShareMinutes:F0} minutes, so every other data source waited that long. RefreshMode={RefreshMode}.",
                    dataSource.Name,
                    dataSource.Id,
                    runDuration.TotalMinutes,
                    context.Share.MaxDuration.TotalMinutes,
                    refreshMode);

            //
            // While this run is still active, that is the follow-up run every request during a run
            // leaves behind. It waits in the back lane, behind every data source which begins a
            // pass and behind the other ones which carry on, so a data source which takes hours
            // gives the others their turn, cf. GetQueueLane. Should the user ask for a run of their
            // own in the meantime, the two merge into one.
            //
            if (outcome is IndexedRunOutcome.MORE_TO_DO)
                await this.QueueDataSourceAsync(dataSource, true, DataSourceEmbeddingRefreshMode.CONTINUATION);
        }
        finally
        {
            //
            // Only a run which worked on documents put load on the embedding provider, so only such
            // a step makes the next one wait, even when it failed or stopped halfway:
            //
            if (context?.ShareStartedUtc is not null)
                this.pauseBetweenSteps.RecordStepEnded(DateTimeOffset.UtcNow);

            //
            // A pass lives only while the last step left more to do. Whatever else ended this run,
            // the next one begins anew, and tries every document which failed so far once more:
            //
            if (outcome is not IndexedRunOutcome.MORE_TO_DO)
                this.passes.TryRemove(dataSource.Id, out _);
        }
    }

    private async Task DeleteCollectionAsync(string collectionName, VectorStoreClient? vectorStore, CancellationToken token)
    {
        vectorStore ??= await databaseClientProvider.GetVectorStoreAsync(token);
        if (!vectorStore.IsAvailable)
        {
            logger.LogWarning("Could not delete embedding collection '{CollectionName}' because the vector store '{VectorStoreName}' is unavailable.", collectionName, vectorStore.Name);
            return;
        }

        await vectorStore.DeleteVectorStore(collectionName, token);
    }

    private async Task WaitForInitialSettingsAndBootstrapAsync(CancellationToken token)
    {
        while (!token.IsCancellationRequested)
        {
            if (settingsManager.HasCompletedInitialSettingsLoad
                && !string.IsNullOrWhiteSpace(SettingsManager.ConfigDirectory)
                && !string.IsNullOrWhiteSpace(SettingsManager.DataDirectory))
            {
                break;
            }

            await Task.Delay(250, token);
        }

        token.ThrowIfCancellationRequested();

        //
        // The embedding providers and data sources of an organization come with its configuration
        // plugin. On a new computer, or after restoring a backup, the settings do not hold them yet,
        // and the first run would find such a data source without its embedding provider:
        //
        if (!await WaitForFirstPluginLoadAsync(PluginFactory.FirstLoadCompleted, FIRST_PLUGIN_LOAD_TIMEOUT, token))
            logger.LogWarning("The plugins were not loaded within {TimeoutSeconds:F0} seconds. Indexing starts with the settings as they are, without what the configuration of an organization may add later.", FIRST_PLUGIN_LOAD_TIMEOUT.TotalSeconds);

        await this.DeleteOrphanedMailboxIndexesAsync(token);

        logger.LogInformation("Embedding background service is ready. Running the initial persisted hash check before activating file watchers.");
        await this.RunInitialDataSourceHashCheckAsync(token);
    }

    /// <summary>
    /// Waits until the plugins were loaded for the first time, but not longer than the given time.
    /// </summary>
    /// <param name="firstLoad">Completes once the plugins were loaded, cf. PluginFactory.FirstLoadCompleted.</param>
    /// <param name="timeout">How long to wait at most.</param>
    /// <param name="token">The cancellation token.</param>
    /// <returns>True when the plugins were loaded in time, false when the time ran out.</returns>
    internal static async Task<bool> WaitForFirstPluginLoadAsync(Task firstLoad, TimeSpan timeout, CancellationToken token)
    {
        try
        {
            await firstLoad.WaitAsync(timeout, token);
            return true;
        }
        catch (TimeoutException)
        {
            return false;
        }
    }

    private async Task RunInitialDataSourceHashCheckAsync(CancellationToken token)
    {
        if (!settingsManager.ConfigurationData.App.DataSourceIndexing.AutomaticRefresh)
        {
            logger.LogInformation("Automatic local data source refresh is disabled. Startup hash checks and file watchers are disabled.");
            this.RemoveAllWatchers();
            return;
        }

        if (Interlocked.Exchange(ref this.startupHashCheckStarted, 1) == 1)
            return;

        this.RemoveAllWatchers();

        var supportedDataSources = this.GetConfiguredIndexedSources();

        logger.LogInformation(
            "Starting initial persisted hash check for {DataSourceCount} supported internal data source(s). Incomplete or failed local RAG embedding state will be retried during this pass. File watchers will be activated after this check completes.",
            supportedDataSources.Count);

        //
        // Every data source gets its row before the first run starts. This pass works through them
        // one after the other, and re-indexing a large source takes its time: without this, the
        // embeddings page would show the one source being worked on and nothing else, which reads
        // as if the others were gone rather than waiting their turn. The queueing path does the
        // same thing when it reserves a slot, which is why it never had this problem.
        //
        foreach (var dataSource in supportedDataSources)
        {
            if (this.statuses.TryGetValue(dataSource.Id, out var knownStatus) && knownStatus.State is DataSourceEmbeddingState.RUNNING)
                continue;

            // No run comes for a data source whose updates are paused, so it shows as paused right away:
            if (dataSource.AreUpdatesPaused)
            {
                await this.PublishPausedStatusAsync(dataSource, token);
                continue;
            }

            this.statuses[dataSource.Id] = this.GetQueuedStatus(dataSource);
        }

        // One message for the whole list, rather than one per data source:
        PublishStatusChanged();

        foreach (var dataSource in supportedDataSources)
        {
            token.ThrowIfCancellationRequested();
            if (dataSource.AreUpdatesPaused)
            {
                logger.LogInformation("Skipping the initial hash check of data source '{DataSourceName}' ({DataSourceId}) because its updates are paused.", dataSource.Name, dataSource.Id);
                continue;
            }

            //
            // A data source which runs, or waits in the queue, gets its run that way already.
            // Running it here as well would run it twice in a row, or next to the run going on.
            //
            if (!this.runQueue.TryBeginRun(dataSource.Id))
            {
                logger.LogDebug("Skipping the initial hash check of data source '{DataSourceName}' ({DataSourceId}) because it is running or queued already.", dataSource.Name, dataSource.Id);
                continue;
            }

            await this.RunDataSourceAsync(dataSource.Id, DataSourceEmbeddingRefreshMode.STARTUP_HASH_CHECK, token);
        }

        if (!settingsManager.ConfigurationData.App.DataSourceIndexing.AutomaticRefresh)
        {
            Volatile.Write(ref this.startupHashCheckCompleted, 0);
            Interlocked.Exchange(ref this.startupHashCheckStarted, 0);
            logger.LogInformation("Automatic local data source refresh was disabled before the initial hash check completed. File watchers remain inactive.");
            this.RemoveAllWatchers();
            return;
        }

        Volatile.Write(ref this.startupHashCheckCompleted, 1);
        logger.LogInformation("Completed initial persisted hash check. Activating file watchers for automatic local data source refresh.");
        this.RefreshWatchers();
    }

    private bool IsSupportedIndexedSource(IDataSourceBase dataSource)
    {
        //
        // Local RAG is a preview feature, so nothing here may run while it is switched off. This is
        // the one place to decide that: every path which scans files, starts a watcher, creates the
        // index database or sends text to an embedding provider asks this question first.
        //
        // Checking the feature instead of relying on "no data sources configured" also covers the
        // case where somebody enabled the feature, configured local data sources, and switched the
        // feature off again. Their data sources stay in the settings, and without this check the
        // service would keep indexing them.
        //
        if (!PreviewFeatures.PRE_RAG_2024.IsEnabled(settingsManager))
            return false;

        // Mailboxes are a preview of their own, on top of local RAG:
        if (dataSource is DataSourceMailbox && !PreviewFeatures.PRE_MAILBOXES_2026.IsEnabled(settingsManager))
            return false;

        return this.TryGetIndexer(dataSource, out _);
    }

    /// <summary>
    /// Whether an embedding provider of the given confidence level may read a data source.
    /// </summary>
    /// <remarks>
    /// A mailbox is stricter than the other data sources: without a level of its own, it is closed
    /// to every provider rather than open to all, cf. AllowsMailboxConfidenceLevel.
    /// </remarks>
    /// <param name="dataSource">The data source to index.</param>
    /// <param name="embeddingProviderConfidence">The confidence level of the embedding provider.</param>
    /// <returns>True when the provider may embed the content of the data source.</returns>
    internal static bool AllowsEmbedding(IIndexedDataSource dataSource, ConfidenceLevel embeddingProviderConfidence) => dataSource is DataSourceMailbox
        ? embeddingProviderConfidence.AllowsMailboxConfidenceLevel(dataSource.ConfidenceLevel)
        : embeddingProviderConfidence.AllowsDataSourceConfidenceLevel(dataSource.ConfidenceLevel);

    /// <summary>
    /// Whether a transcription provider of the given confidence level may hear the audio and video files of a data source.
    /// </summary>
    /// <remarks>
    /// The transcription provider receives the content of the data source just like the embedding
    /// provider does, so the same rule applies to both, cf. AllowsEmbedding.
    /// </remarks>
    /// <param name="dataSource">The data source to index.</param>
    /// <param name="transcriptionProviderConfidence">The confidence level of the transcription provider.</param>
    /// <returns>True when the provider may transcribe the media files of the data source.</returns>
    internal static bool AllowsTranscription(IIndexedDataSource dataSource, ConfidenceLevel transcriptionProviderConfidence) => AllowsEmbedding(dataSource, transcriptionProviderConfidence);

    /// <summary>
    /// The configured data sources this service indexes, from every list which holds some.
    /// </summary>
    /// <remarks>
    /// The one place which knows where data sources are kept: in DataSources those which classic
    /// RAG and its AI operations see as well, in Mailboxes those which only the mail tools read. Whatever
    /// works through all of them, or looks one up by its id, goes through here.
    /// </remarks>
    /// <returns>The data sources, those from DataSources first.</returns>
    private IReadOnlyList<IIndexedDataSource> GetConfiguredIndexedSources() => settingsManager.ConfigurationData.DataSources
        .OfType<IIndexedDataSource>()
        .Concat(settingsManager.ConfigurationData.Mailboxes.Select(mailbox => (IIndexedDataSource)mailbox))
        .Where(this.IsSupportedIndexedSource)
        .ToList();

    /// <summary>
    /// Finds the indexer which reads a data source.
    /// </summary>
    /// <param name="dataSource">The data source.</param>
    /// <param name="indexer">The indexer, when there is one for this kind of data source.</param>
    /// <returns>True when an indexer was found.</returns>
    private bool TryGetIndexer(IDataSourceBase dataSource, [NotNullWhen(true)] out IIndexedSourceIndexer? indexer)
    {
        indexer = this.indexers.FirstOrDefault(candidate => candidate.Supports(dataSource));
        return indexer is not null;
    }

    /// <summary>
    /// Finds the configured data source this service indexes under a given id.
    /// </summary>
    /// <remarks>
    /// The one place which looks a data source up by its id. Every run, every follow-up and every
    /// request from the UI goes through here, so a data source which is no longer configured, or
    /// which this service does not index, is turned away the same way everywhere.
    /// </remarks>
    /// <param name="dataSourceId">The id of the data source.</param>
    /// <param name="dataSource">The data source, when it is configured and indexed by this service.</param>
    /// <returns>True when such a data source was found.</returns>
    private bool TryGetConfiguredIndexedSource(string dataSourceId, [NotNullWhen(true)] out IIndexedDataSource? dataSource)
    {
        dataSource = this.GetConfiguredIndexedSources().FirstOrDefault(source => source.Id.Equals(dataSourceId, StringComparison.OrdinalIgnoreCase));
        return dataSource is not null;
    }

    private bool TryResolveEmbeddingProvider(IDataSourceBase dataSource, [NotNullWhen(true)] out EmbeddingProvider? embeddingProvider)
        => DataSourceEmbeddingProviders.TryResolve(settingsManager, dataSource, out embeddingProvider);

    /// <summary>
    /// Makes the stored index of a data source fit the embedding settings of a run.
    /// </summary>
    /// <remarks>
    /// An index whose embedding signature changed is thrown away, unless only the place of the model
    /// changed and the embedding provider computes the stored vectors, cf. EmbeddingEquivalenceCheck.
    /// Then it stays with every document, and the current settings are stored with it. When the check
    /// cannot ask the embedding provider, the index stays as it is and the run ends here: the data
    /// source shows the failure, stays out of every search because of the other signature, and the
    /// next run checks again.
    ///
    /// The provider passed the confidence check of the data source before this, so the chunk texts
    /// the check sends may go to it.
    /// </remarks>
    /// <param name="dataSource">The data source of the run.</param>
    /// <param name="embeddingProvider">The embedding provider of the run.</param>
    /// <param name="provider">The provider which reaches the embedding provider.</param>
    /// <param name="embeddingSignature">The embedding signature of the run.</param>
    /// <param name="collectionName">The name of the vector store of the data source.</param>
    /// <param name="vectorStore">The vector store.</param>
    /// <param name="indexStore">The index store.</param>
    /// <param name="token">The cancellation token.</param>
    /// <returns>The manifest to index with, or null when the run ends without touching the index.</returns>
    private async Task<DataSourceEmbeddingManifest?> EnsureCompatibleManifestAsync(
        IIndexedDataSource dataSource,
        EmbeddingProvider embeddingProvider,
        IProvider provider,
        string embeddingSignature,
        string collectionName,
        VectorStoreClient vectorStore,
        IndexStoreClient indexStore,
        CancellationToken token)
    {
        var manifest = await indexStore.GetManifestAsync(dataSource.Id, token);

        logger.LogInformation(
            "Loaded persisted local RAG index manifest for data source '{DataSourceName}' ({DataSourceId}). StoredFiles={StoredFiles}, StoredPermanentFailures={StoredPermanentFailures}, StoredSourceHashPrefix={StoredSourceHashPrefix}, StoredSignaturePrefix={StoredSignaturePrefix}, CurrentSignaturePrefix={CurrentSignaturePrefix}.",
            dataSource.Name,
            dataSource.Id,
            manifest.Files.Count,
            manifest.PermanentFailures.Count,
            ShortHash(manifest.SourceHash),
            ShortHash(manifest.EmbeddingSignature),
            ShortHash(embeddingSignature));

        var chunkingSignature = BuildChunkingSignature(dataSource, embeddingProvider);
        EmbeddingEquivalenceResult? equivalence = null;
        if (EmbeddingEquivalenceCheck.IsCandidate(manifest.EmbeddingSignature, manifest.ChunkingSignature, manifest.VectorSize, embeddingSignature, chunkingSignature))
        {
            logger.LogInformation(
                "Only the place of the embedding model changed for data source '{DataSourceName}' ({DataSourceId}). Checking whether embedding provider '{EmbeddingProviderId}' computes the stored vectors before discarding them.",
                dataSource.Name,
                dataSource.Id,
                embeddingProvider.Id);

            equivalence = await EmbeddingEquivalenceCheck.RunAsync(dataSource, embeddingProvider, provider, indexStore, vectorStore, settingsManager, null, logger, token);
        }

        switch (EmbeddingEquivalenceCheck.Decide(manifest.EmbeddingSignature, embeddingSignature, equivalence?.Verdict))
        {
            case StoredIndexDecision.HOLD:
                logger.LogWarning(
                    "Keeping the index of data source '{DataSourceName}' ({DataSourceId}) and ending the run, since embedding provider '{EmbeddingProviderId}' could not be compared with it.",
                    dataSource.Name,
                    dataSource.Id,
                    embeddingProvider.Id);

                token.ThrowIfCancellationRequested();
                this.UpsertStatus(this.GetFallbackStatus(dataSource, string.Format(TA("AI Studio could not compare the embedding provider '{0}' with the stored index of this data source, so the index stays as it is. Until the comparison succeeds, the data source stays out of your chats. The next indexing tries again. The provider reported: {1}"), embeddingProvider.Name, equivalence?.Failure?.Message ?? string.Empty)));
                return null;

            case StoredIndexDecision.ADOPT:
                logger.LogInformation(
                    "Embedding provider '{EmbeddingProviderId}' computes the stored vectors of data source '{DataSourceName}' ({DataSourceId}). Keeping the index with its {StoredFiles} documents and storing the new embedding settings.",
                    embeddingProvider.Id,
                    dataSource.Name,
                    dataSource.Id,
                    manifest.Files.Count);
                break;

            case StoredIndexDecision.RESET:
                logger.LogInformation(
                    "Embedding configuration changed for data source '{DataSourceName}' ({DataSourceId}). Resetting persisted embedding state and collection '{CollectionName}'.",
                    dataSource.Name,
                    dataSource.Id,
                    collectionName);
                logger.LogDebug(
                    "Embedding signature mismatch for data source '{DataSourceName}' ({DataSourceId}). StoredSignature='{StoredEmbeddingSignature}', CurrentSignature='{CurrentEmbeddingSignature}'.",
                    dataSource.Name,
                    dataSource.Id,
                    manifest.EmbeddingSignature,
                    embeddingSignature);
                await this.ResetPersistedStateAsync(dataSource.Id, vectorStore, indexStore, token);
                manifest = await indexStore.GetManifestAsync(dataSource.Id, token);
                break;

            case StoredIndexDecision.KEEP:
                break;
        }

        if (!string.Equals(manifest.EmbeddingProviderId, embeddingProvider.Id, StringComparison.OrdinalIgnoreCase) ||
            !string.Equals(manifest.EmbeddingSignature, embeddingSignature, StringComparison.Ordinal))
        {
            manifest.EmbeddingProviderId = embeddingProvider.Id;
            manifest.EmbeddingSignature = embeddingSignature;
        }

        await indexStore.UpsertDataSourceAsync(
            dataSource.Id,
            dataSource.Type.ToString(),
            manifest.EmbeddingProviderId,
            manifest.EmbeddingSignature,
            manifest.SourceHash,
            manifest.VectorSize,
            token);

        //
        // Written right after the embedding signature it belongs to, so that both describe the same
        // stored chunks. A data source indexed before v26.12.2 gains it with its first run here.
        //
        if (!string.Equals(manifest.ChunkingSignature, chunkingSignature, StringComparison.Ordinal))
        {
            await indexStore.UpdateChunkingSignatureAsync(dataSource.Id, chunkingSignature, token);
            manifest.ChunkingSignature = chunkingSignature;
        }

        return manifest;
    }

    private DataSourceEmbeddingStatus CreateStatus(
        IDataSourceBase dataSource,
        DataSourceEmbeddingState state,
        int totalDocuments,
        int indexedDocuments,
        int failedDocuments,
        string currentDocument = "",
        string lastError = "",
        IReadOnlyList<DataSourceEmbeddingFailure>? failures = null,
        int permanentlySkippedDocuments = 0,
        int? currentDocumentBlock = null,
        int? currentDocumentPage = null,
        bool vectorStoreUnreadable = false,
        DateTimeOffset? lastSyncUtc = null)
    {
        return new DataSourceEmbeddingStatus(
            dataSource.Id,
            dataSource.Name,
            dataSource.Type,
            state,
            totalDocuments,
            indexedDocuments,
            failedDocuments,
            currentDocument,
            lastError,
            failures?.ToList() ?? [],
            permanentlySkippedDocuments,
            currentDocumentBlock,
            currentDocumentPage,
            vectorStoreUnreadable,
            LastSyncUtc: lastSyncUtc);
    }

    /// <summary>
    /// Shows a data source as waiting for its next run.
    /// </summary>
    /// <param name="dataSource">The data source.</param>
    /// <returns>Its status so far as a queued one, or an empty queued status when it has none yet.</returns>
    private DataSourceEmbeddingStatus GetQueuedStatus(IDataSourceBase dataSource) => this.statuses.TryGetValue(dataSource.Id, out var status)
        ? AsQueued(status, dataSource)
        : this.CreateStatus(dataSource, DataSourceEmbeddingState.QUEUED, 0, 0, 0);

    /// <summary>
    /// Turns the status of a data source into one which waits for the next run.
    /// </summary>
    /// <remarks>
    /// Keeps what the row showed of the runs so far: the counts, the documents skipped for good, the
    /// failures with the sentence about the data source as a whole, and the last sync. A data source
    /// which pauses after its share of the work shows its progress that way, instead of a bar which
    /// jumps back with every step.
    ///
    /// Clears what belongs to a run going on: the current document, and whatever the user was asked
    /// to decide. The next run asks that anew when it still applies. The name comes from the data
    /// source, since it may have been renamed in the meantime. A data source which waits for a run
    /// is no longer paused.
    /// </remarks>
    /// <param name="status">The status so far.</param>
    /// <param name="dataSource">The data source.</param>
    /// <returns>The queued status.</returns>
    internal static DataSourceEmbeddingStatus AsQueued(DataSourceEmbeddingStatus status, IDataSourceBase dataSource) => status with
    {
        DataSourceName = dataSource.Name,
        DataSourceType = dataSource.Type,
        State = DataSourceEmbeddingState.QUEUED,
        CurrentDocument = string.Empty,
        CurrentDocumentBlock = null,
        CurrentDocumentPage = null,
        VectorStoreUnreadable = false,
        Attention = DataSourceAttention.NONE,
        PendingRemovalCount = null,
        PauseReason = DataSourceUpdatesPause.NONE,
        PausedSinceUtc = null,
    };

    private DataSourceEmbeddingStatus GetFallbackStatus(IDataSourceBase dataSource, string errorMessage)
    {
        return this.CreateStatus(
            dataSource,
            DataSourceEmbeddingState.FAILED,
            0,
            0,
            1,
            lastError: errorMessage,
            failures: [new DataSourceEmbeddingFailure(dataSource.Name, errorMessage, DateTimeOffset.UtcNow)]);
    }

    /// <remarks>
    /// Deliberately not the message which came from the runtime: that one names a store name and a
    /// path, is written in English for the log file, and says nothing about what happens next. What
    /// the user needs to read is what this means for their chats and where the way out is.
    /// </remarks>
    private DataSourceEmbeddingStatus GetUnreadableVectorStoreStatus(IDataSourceBase dataSource) =>
        this.GetRepairStatus(dataSource, string.Format(TA("The index of the data source '{0}' cannot be read anymore. The data source stays out of your chats until its index was built anew. Use the repair action to start that."), dataSource.Name));

    /// <remarks>
    /// The same way out as for a store which cannot be read, cf. GetUnreadableVectorStoreStatus.
    /// </remarks>
    private DataSourceEmbeddingStatus GetMissingVectorStoreStatus(IDataSourceBase dataSource) =>
        this.GetRepairStatus(dataSource, string.Format(TA("The index of the data source '{0}' is missing. The data source stays out of your chats until its index was built anew. Use the repair action to start that."), dataSource.Name));

    /// <summary>
    /// Shows a data source as waiting for the user to have its index built anew, cf. NeedsIndexRepair.
    /// </summary>
    /// <param name="dataSource">The data source.</param>
    /// <param name="errorMessage">What is wrong with the index, and where the way out is.</param>
    /// <returns>The failed status, which offers the repair.</returns>
    private DataSourceEmbeddingStatus GetRepairStatus(IDataSourceBase dataSource, string errorMessage)
    {
        return this.CreateStatus(
            dataSource,
            DataSourceEmbeddingState.FAILED,
            0,
            0,
            1,
            lastError: errorMessage,
            failures: [new DataSourceEmbeddingFailure(dataSource.Name, errorMessage, DateTimeOffset.UtcNow)],
            vectorStoreUnreadable: true);
    }

    /// <summary>
    /// Stops the active run of a data source, whatever it works for.
    /// </summary>
    /// <param name="dataSource">The data source.</param>
    /// <param name="reason">Why, for the log, e.g., "it was deleted".</param>
    /// <returns>The run, or null when none is going on.</returns>
    private DataSourceRunControl? CancelActiveDataSourceRun(IDataSourceBase dataSource, string reason)
    {
        if (!this.activeRuns.TryGetValue(dataSource.Id, out var activeRun))
            return null;

        logger.LogInformation(
            "Canceling the active embedding run for data source '{DataSourceName}' ({DataSourceId}) because {Reason}.",
            dataSource.Name,
            dataSource.Id,
            reason);

        return TryCancelRun(activeRun) ? activeRun : null;
    }

    /// <summary>
    /// Stops the outdated run of a data source, and queues the run which starts over with the current settings.
    /// </summary>
    /// <remarks>
    /// For a run already found to be outdated. The queue checks again before it stops anything, so
    /// a run whose settings were changed back in the meantime carries on.
    /// </remarks>
    /// <param name="dataSourceId">The id of the data source.</param>
    private Task StopOutdatedDataSourceRunAsync(string dataSourceId)
    {
        // Through the queue, which stops the run once the next one is certain:
        if (this.TryGetConfiguredIndexedSource(dataSourceId, out var dataSource))
            return this.QueueDataSourceAsync(dataSource);

        // The data source is gone, so there is nothing to start over:
        this.CancelOutdatedDataSourceRun(dataSourceId);
        return Task.CompletedTask;
    }

    /// <summary>
    /// Stops the active run of a data source when it works for embedding settings or a selection of
    /// documents which no longer apply.
    /// </summary>
    /// <remarks>
    /// Only what the run signature covers counts, cf. GetRunSignature: another embedding model, other
    /// chunk settings, other file patterns, exclusions, switches, or size limit of a folder, a deleted
    /// embedding provider, or one which may no longer read the data source. A changed name or a
    /// changed document leaves the run alone. Whoever calls this has to make sure a run follows which
    /// starts over with the current settings.
    /// </remarks>
    /// <param name="dataSourceId">The id of the data source.</param>
    private void CancelOutdatedDataSourceRun(string dataSourceId)
    {
        if (!this.activeRuns.TryGetValue(dataSourceId, out var activeRun))
            return;

        var currentRunSignature = this.GetCurrentRunSignature(dataSourceId);
        DataSourceRunSignature? runSignature;
        lock (this.runSignatureLock)
        {
            runSignature = activeRun.RunSignature;
            if (!IsRunOutdated(runSignature, currentRunSignature))
                return;
        }

        //
        // The selection is a long text, of which a prefix tells nothing apart. Whether it changed is
        // what the log needs:
        //
        logger.LogInformation(
            "Canceling the active embedding run for data source '{DataSourceId}' because its embedding settings or the documents it selects changed, or its embedding provider may no longer read it. RunSignaturePrefix={RunSignaturePrefix}, CurrentSignaturePrefix={CurrentSignaturePrefix}, SelectionChanged={SelectionChanged}.",
            dataSourceId,
            ShortHash(runSignature?.EmbeddingSignature ?? string.Empty),
            currentRunSignature == DataSourceRunSignature.NONE ? "<no run would start>" : ShortHash(currentRunSignature.EmbeddingSignature),
            currentRunSignature != DataSourceRunSignature.NONE && !string.Equals(runSignature?.SelectionSignature, currentRunSignature.SelectionSignature, StringComparison.Ordinal));

        TryCancelRun(activeRun);
    }

    /// <summary>
    /// The embedding settings and the selection of documents a run of a data source would start with now, as GetRunSignature describes them.
    /// </summary>
    /// <param name="dataSourceId">The id of the data source.</param>
    /// <returns>The run signature, or NONE when no run would start: the data source is gone, its embedding provider is, or that provider may not read it.</returns>
    private DataSourceRunSignature GetCurrentRunSignature(string dataSourceId)
    {
        if (!this.TryGetConfiguredIndexedSource(dataSourceId, out var dataSource))
            return DataSourceRunSignature.NONE;

        if (!this.TryResolveEmbeddingProvider(dataSource, out var embeddingProvider))
            return DataSourceRunSignature.NONE;

        return GetRunSignature(dataSource, embeddingProvider, embeddingProvider.GetConfidenceLevel(settingsManager));
    }

    /// <summary>
    /// Asks a run to stop.
    /// </summary>
    /// <param name="run">The run.</param>
    /// <returns>False when the run has ended already.</returns>
    private static bool TryCancelRun(DataSourceRunControl run)
    {
        try
        {
            run.TokenSource.Cancel();
            return true;
        }
        catch (ObjectDisposedException)
        {
            return false;
        }
    }

    private async Task QueuePendingDataSourceRunAsync(string dataSourceId, CancellationToken token)
    {
        IIndexedDataSource? dataSource = null;
        var isConfigured = !token.IsCancellationRequested && this.TryGetConfiguredIndexedSource(dataSourceId, out dataSource);

        //
        // The updates of the data source were paused before or during the run, so there is no
        // follow-up. Whatever the run published last, e.g., its progress before it noticed being
        // stopped, the row shows the data source as paused:
        //
        if (isConfigured && dataSource is not null && dataSource.AreUpdatesPaused)
        {
            this.runQueue.TryComplete(dataSourceId, false, out _);
            await this.PublishPausedStatusAsync(dataSource, token);
            return;
        }

        if (!this.runQueue.TryComplete(dataSourceId, isConfigured, out var refreshMode))
            return;

        if (dataSource is null)
        {
            this.runQueue.Release(dataSourceId);
            return;
        }

        var lane = this.GetQueueLane(dataSourceId);
        logger.LogInformation("Queueing one follow-up embedding run for data source '{DataSourceName}' ({DataSourceId}) after changes arrived during the previous run, or after it did its share of the work. RefreshMode={RefreshMode}, Lane={Lane}.", dataSource.Name, dataSource.Id, refreshMode, lane);

        this.UpsertStatus(this.GetQueuedStatus(dataSource));

        try
        {
            await this.runQueue.EnqueueAsync(dataSourceId, lane, token);
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested)
        {
            this.runQueue.Release(dataSourceId);
        }
    }

    /// <summary>
    /// Picks the lane of the queue in which the next run of a data source waits.
    /// </summary>
    /// <remarks>
    /// A data source which carries on a pass waits behind every data source which begins one. A
    /// mailbox at its interval therefore waits for one step at most, rather than for hours behind a
    /// large folder. Since a pass begins without one, every pass gets one step in the front lane at
    /// most: no data source keeps the front lane to itself, however long it takes.
    ///
    /// Asked when the run is enqueued, and only then. For a follow-up run, that is after the run
    /// before it ended, which kept or dropped the pass by then.
    /// </remarks>
    /// <param name="dataSourceId">The id of the data source.</param>
    /// <returns>The back lane while the data source has a pass, the front lane otherwise.</returns>
    private DataSourceQueueLane GetQueueLane(string dataSourceId) => this.passes.ContainsKey(dataSourceId) ? DataSourceQueueLane.BACK : DataSourceQueueLane.FRONT;

    private void UpsertStatus(DataSourceEmbeddingStatus status)
    {
        this.statuses[status.DataSourceId] = status;
        PublishStatusChanged();
    }

    private static void PublishStatusChanged()
    {
        _ = MessageBus.INSTANCE.SendMessage(null, Event.RAG_EMBEDDING_STATUS_CHANGED, true);
    }
}
