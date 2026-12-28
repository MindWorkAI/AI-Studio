using AIStudio.Provider;
using AIStudio.Settings.DataModel;
using AIStudio.Tools.Databases.IndexStore;
using AIStudio.Tools.PluginSystem;

using static AIStudio.Tools.Services.Indexing.IndexingLogFormat;

namespace AIStudio.Tools.Services.Indexing;

/// <summary>
/// How far an indexing run got through the documents of its data source, and what became of each.
/// </summary>
/// <remarks>
/// Counts the documents, keeps the list of failures and turns both into the status the embedding
/// page shows. What happens to a document after it was indexed, or after it failed, is the same for
/// every kind of data source, so that is decided here as well: the stores learn about it, the
/// manifest follows, and the user hears about it the way the failure deserves. So is when a run did
/// its share of the work and leaves the rest to another one.
/// </remarks>
/// <param name="context">The run the documents are indexed in.</param>
/// <param name="totalDocuments">How many documents the data source has, readable or not.</param>
/// <param name="failedInputs">How many of them could not even be looked at.</param>
/// <param name="lastInputError">Why the last of those could not be looked at, or an empty string.</param>
/// <param name="inputFailures">The failures of those which could not be looked at.</param>
/// <param name="logger">The logger of the embedding service, so the log reads the same whoever writes it.</param>
/// <param name="inputIgnoredFiles">Files found during enumeration but intentionally not selected for indexing.</param>
/// <param name="filePatternExclusions">Files intentionally excluded by the configured patterns or the exclusion list, summarized by file type.</param>
/// <param name="excludedFolders">Folders intentionally left out by the exclusion list, summarized by name.</param>
/// <param name="gitRepositories">The Git repositories of a folder data source, and what the index does with each, cf. DataSourceGitRepository.</param>
internal sealed class DocumentRunProgress(IndexedRunContext context, int totalDocuments, int failedInputs, string lastInputError, IEnumerable<DataSourceEmbeddingFailure> inputFailures, ILogger logger, IEnumerable<DataSourceEmbeddingIgnoredFile>? inputIgnoredFiles = null, IEnumerable<DataSourceEmbeddingFilePatternGroup>? filePatternExclusions = null, IEnumerable<DataSourceEmbeddingExcludedFolderGroup>? excludedFolders = null, IEnumerable<DataSourceGitRepository>? gitRepositories = null)
{
    /// <summary>
    /// How often the block progress within one document is reported to the user interface at most.
    /// </summary>
    private static readonly TimeSpan BLOCK_PROGRESS_INTERVAL = TimeSpan.FromSeconds(3);

    /// <summary>
    /// How many of the files which changed since the listing the log names at most.
    /// </summary>
    private const int MAX_CHANGED_FILE_EXAMPLES = 3;

    private readonly List<DataSourceEmbeddingFailure> failures = inputFailures.ToList();

    private readonly IReadOnlyList<DataSourceEmbeddingIgnoredFile> ignoredFiles = inputIgnoredFiles?.ToList() ?? [];

    private readonly IReadOnlyList<DataSourceEmbeddingFilePatternGroup> filePatternExclusions = filePatternExclusions?.ToList() ?? [];

    private readonly IReadOnlyList<DataSourceEmbeddingExcludedFolderGroup> excludedFolders = excludedFolders?.ToList() ?? [];

    private readonly IReadOnlyList<DataSourceGitRepository> gitRepositories = gitRepositories?.ToList() ?? [];

    /// <summary>
    /// The documents this run read, whether indexing them worked or not, cf. HasDoneItsShare.
    /// </summary>
    private int readDocuments;

    /// <summary>
    /// The documents this run read which failed at the embedding provider, cf. PauseRunAsync.
    /// </summary>
    private int failedAtProvider;

    /// <summary>
    /// The documents this run read which failed for any other reason which may pass, cf. PauseRunAsync.
    /// </summary>
    private int failedOtherwise;

    /// <summary>
    /// The files this run did not read since they changed after it listed them, cf. RecordChangedSinceListing.
    /// </summary>
    private int changedSinceListing;

    /// <summary>
    /// The first few of those files, for the log.
    /// </summary>
    private readonly List<string> changedSinceListingExamples = [];

    private static string TB(string fallbackEN) => I18N.I.T(fallbackEN, typeof(DocumentRunProgress).Namespace, nameof(DocumentRunProgress));

    /// <summary>
    /// Makes the progress of a run which reads nothing, showing the data source as the index holds it.
    /// </summary>
    /// <remarks>
    /// For a run which stops before it looks at a single document, e.g. because the server of a
    /// mailbox or the folder of a data source cannot be reached. The documents skipped for good keep
    /// their place in the list, so the user still sees why.
    /// </remarks>
    /// <param name="context">The run.</param>
    /// <param name="indexedDocuments">How many documents the index holds.</param>
    /// <param name="logger">The logger of the embedding service.</param>
    /// <param name="gitRepositories">The Git repositories of a folder data source, once the run listed them.</param>
    /// <returns>The progress, ready to publish the stored state or why the run stopped.</returns>
    public static DocumentRunProgress FromStoredState(IndexedRunContext context, int indexedDocuments, ILogger logger, IEnumerable<DataSourceGitRepository>? gitRepositories = null)
    {
        var permanentFailures = context.Manifest.PermanentFailures;
        var progress = new DocumentRunProgress(context, indexedDocuments + permanentFailures.Count, 0, string.Empty, [], logger, gitRepositories: gitRepositories);
        progress.RecordUnchanged(indexedDocuments);
        foreach (var (key, failure) in permanentFailures)
            progress.RecordStillUnreadable(key, failure);

        return progress;
    }

    public int TotalDocuments => totalDocuments;

    /// <summary>
    /// Documents which were left alone because nothing changed since they were indexed.
    /// </summary>
    public int UnchangedDocuments { get; private set; }

    /// <summary>
    /// Documents which were not read because they failed for a reason of their own before.
    /// </summary>
    public int PermanentlySkippedDocuments { get; private set; }

    /// <summary>
    /// Documents which were indexed in this run.
    /// </summary>
    public int IndexedDocuments { get; private set; }

    public int NewDocuments { get; private set; }

    public int ChangedDocuments { get; private set; }

    public int FailedDocuments { get; private set; } = failedInputs;

    public string LastError { get; private set; } = lastInputError;

    /// <summary>
    /// When the data source was last worked through as a whole, for those which are synced rather
    /// than watched. Every status of the run carries it.
    /// </summary>
    public DateTimeOffset? LastSyncUtc { get; set; }

    /// <summary>
    /// Documents which need nothing more in this run, whether they were indexed now or before.
    /// </summary>
    public int DoneDocuments => this.UnchangedDocuments + this.IndexedDocuments;

    /// <summary>
    /// Counts documents which nothing changed about since they were indexed.
    /// </summary>
    /// <param name="count">How many of them.</param>
    public void RecordUnchanged(int count = 1) => this.UnchangedDocuments += count;

    /// <summary>
    /// Counts a document which is not read again, because it failed for a reason of its own before
    /// and has not changed since.
    /// </summary>
    /// <param name="documentKey">The key of the document.</param>
    /// <param name="failure">Why it failed back then.</param>
    public void RecordStillUnreadable(string documentKey, PermanentIndexingFailureRecord failure)
    {
        this.PermanentlySkippedDocuments++;

        // The stored reason keeps its place in the list, so the user still sees why:
        this.failures.Add(AsStoredFailure(documentKey, failure));
    }

    /// <summary>
    /// What the list of failures shows about a document which failed for a reason of its own before, and has not changed since.
    /// </summary>
    /// <param name="documentKey">The key of the document.</param>
    /// <param name="failure">Why it failed back then.</param>
    /// <returns>The failure, as the list shows it.</returns>
    internal static DataSourceEmbeddingFailure AsStoredFailure(string documentKey, PermanentIndexingFailureRecord failure) =>
        new(documentKey, failure.Message, failure.OccurredAtUtc, ExtractionCode: failure.Code, IsPermanent: true);

    /// <summary>
    /// Skips a document which failed during an earlier step of the same pass, unless it changed since.
    /// </summary>
    /// <remarks>
    /// Such a document counts as failed, and its failure keeps its place in the list, the same as in
    /// the step which read it. The counts stay right even when documents were deleted in between,
    /// since only what the step comes across is counted. Should the document still be there once the
    /// pass is through, the next pass tries it again.
    /// </remarks>
    /// <param name="documentKey">The key of the document.</param>
    /// <param name="fingerprint">The fingerprint of the document as it is now.</param>
    /// <returns>True when the document is skipped, and the caller moves on to the next one.</returns>
    public bool SkipIfFailedEarlierInPass(string documentKey, string fingerprint)
    {
        if (!context.Pass.TryGetEarlierFailure(documentKey, fingerprint, out var failure))
            return false;

        this.RecordFailedEarlierInPass(failure);
        return true;
    }

    /// <summary>
    /// Counts a document which was found to have failed during an earlier step of the same pass, cf. SkipIfFailedEarlierInPass.
    /// </summary>
    /// <param name="failure">Why it failed back then, as IndexingPass.TryGetEarlierFailure tells.</param>
    public void RecordFailedEarlierInPass(DataSourceEmbeddingFailure failure)
    {
        this.FailedDocuments++;
        this.LastError = failure.Reason;
        this.failures.Add(failure);
    }

    /// <summary>
    /// Leaves out a file which changed after the run listed it and before the run read it.
    /// </summary>
    /// <remarks>
    /// The file counts as failed until the next run, since the index does not hold it as it is now. A
    /// version indexed before stays, and so does what an earlier attempt left for its vectors. The
    /// file was not read, so it counts neither for the share of the run nor for the question whether
    /// the embedding provider is down, cf. PauseRunAsync.<br/><br/>
    /// Checking out another branch of a Git repository changes hundreds of files at once, so the log
    /// gets one line about all of them when the run ends, cf. LogChangedSinceListing.
    /// </remarks>
    /// <param name="document">The file, with the fingerprint the run listed it with.</param>
    public void RecordChangedSinceListing(EmbeddingDocument document)
    {
        this.RecordPassingFailure(document, FileExtractionErrorCode.NONE);
        this.changedSinceListing++;
        if (this.changedSinceListingExamples.Count < MAX_CHANGED_FILE_EXAMPLES)
            this.changedSinceListingExamples.Add(document.Key);
    }

    /// <summary>
    /// Tells the user interface where the run stands.
    /// </summary>
    /// <param name="currentDocument">The name of the document being worked on, or an empty string.</param>
    /// <param name="currentBlock">The block of that document being worked on, when known.</param>
    /// <param name="currentPage">The page that block is on, when known.</param>
    public void Publish(string currentDocument = "", int? currentBlock = null, int? currentPage = null) =>
        context.PublishStatus(this.CreateStatus(DataSourceEmbeddingState.RUNNING, currentDocument, this.LastError, currentBlock, currentPage));

    /// <summary>
    /// Announces that work on a document starts, and hands out what reports its progress.
    /// </summary>
    /// <param name="document">The document.</param>
    /// <returns>Told about every block of the document, with its number and its page.</returns>
    public Action<int, int?> BeginDocument(EmbeddingDocument document)
    {
        this.Publish(document.DisplayName);

        //
        // What the page says while one document is being worked on. Without it, a document of
        // several thousand pages leaves the same sentence standing for hours, and a progress
        // which never moves cannot be told apart from one which is stuck.
        //
        var lastBlockReportUtc = DateTimeOffset.MinValue;
        return (blockNumber, pageNumber) =>
        {
            //
            // The first block goes out at once, so the line is there instead of blank. After
            // that, at most one message every BLOCK_PROGRESS_INTERVAL: each one re-renders the
            // embedding page, the navigation bar and the table in the settings, and the blocks
            // of a large document arrive far faster than anybody can read them.
            //
            var nowUtc = DateTimeOffset.UtcNow;
            if (blockNumber > 1 && nowUtc - lastBlockReportUtc < BLOCK_PROGRESS_INTERVAL)
                return;

            lastBlockReportUtc = nowUtc;
            this.Publish(document.DisplayName, blockNumber, pageNumber);
        };
    }

    /// <summary>
    /// Records a document as indexed, in the index store as well as in the manifest.
    /// </summary>
    /// <remarks>
    /// Called once the kind of data source is sure the document did not change while it was read.
    /// Until then, the document keeps the version it had, or its index row says it has no chunks
    /// when it is new.<br/><br/>
    /// The row names the new generation first, which every search goes by from then on, and only
    /// then do the other generations go. A crash in between leaves chunks which no search finds,
    /// and which the next indexing of the document removes.
    /// </remarks>
    /// <param name="document">The document.</param>
    /// <param name="indexed">What indexing the document stored.</param>
    /// <param name="isNew">Whether the index knew nothing about it before.</param>
    /// <param name="token">The cancellation token.</param>
    public async Task RecordDocumentIndexedAsync(EmbeddingDocument document, IndexedDocument indexed, bool isNew, CancellationToken token)
    {
        await this.StoreDocumentStateAsync(document.Key, document.State with { ChunkCount = indexed.ChunkCount, Generation = indexed.Generation, EmbeddedAtUtc = DateTimeOffset.UtcNow }, token);
        await context.CompleteDocumentAsync(document.Key, indexed, token);

        this.IndexedDocuments++;
        if (isNew)
            this.NewDocuments++;
        else
            this.ChangedDocuments++;
    }

    /// <summary>
    /// Records a document whose fingerprint changed while its content did not, e.g., a file saved again without edits.
    /// </summary>
    /// <remarks>
    /// Its chunks and vectors stay as they are, under the ids they have. Only the new fingerprint
    /// is written, into the vector store as well as into the index store, the way a relocation
    /// writes it, so the next run finds the document unchanged. Nothing is read through the
    /// runtime, and nothing goes to the embedding provider. An attempt which failed in between and
    /// stays for its vectors is of no use any longer, and goes.
    /// </remarks>
    /// <param name="document">The document, as it would be indexed now.</param>
    /// <param name="storedRecord">What the manifest knows about the document from its last indexing.</param>
    /// <param name="token">The cancellation token.</param>
    public async Task RecordContentUnchangedAsync(EmbeddingDocument document, EmbeddedFileRecord storedRecord, CancellationToken token)
    {
        var state = document.State with { ChunkCount = storedRecord.ChunkCount, EmbeddedAtUtc = storedRecord.EmbeddedAtUtc, TranscriptKey = storedRecord.TranscriptKey, Generation = storedRecord.Generation };
        await context.VectorStore.RelocateEmbeddingFileAsync(context.CollectionName, state.ParentFileId, state.AbsolutePath, state.RelativePath, state.Fingerprint, token);
        token.ThrowIfCancellationRequested();
        await this.StoreDocumentStateAsync(document.Key, state, token);
        await context.KeepOnlyGenerationAsync(document.Key, storedRecord.Generation, token);

        this.UnchangedDocuments++;
    }

    /// <summary>
    /// Writes the row of a document which is in the index from now on, and what the manifest knows about it.
    /// </summary>
    /// <param name="documentKey">The key of the document.</param>
    /// <param name="state">The row.</param>
    /// <param name="token">The cancellation token.</param>
    private async Task StoreDocumentStateAsync(string documentKey, EmbeddingStateFile state, CancellationToken token)
    {
        await context.IndexStore.UpsertFileAsync(context.DataSource.Id, state, token);
        context.Manifest.Files[documentKey] = new EmbeddedFileRecord(state.Fingerprint, state.FileSize, state.LastWriteUtc, state.EmbeddedAtUtc, state.ChunkCount, state.TranscriptKey, state.RelativePath, state.ParentFileId, state.ContentHash, state.Generation);
        context.Manifest.UnfinishedFiles.Remove(documentKey);
        await context.ForgetPermanentFailureAsync(documentKey, token);
        context.Pass.Forget(documentKey);

        this.readDocuments++;
    }

    /// <summary>
    /// Records why a document could not be indexed, and removes what the attempt left behind.
    /// </summary>
    /// <remarks>
    /// A document indexed before keeps the version it had, whatever the failure, cf.
    /// IndexedRunContext.CleanupFailedDocumentAsync. So it stays in the manifest, with the
    /// fingerprint of that version, and the next run tries it again once the pass allows.<br/><br/>
    /// Never called for a cancelled run, nor for a vector store which cannot be read at all: those
    /// are not about one document, and whoever indexes has to let them through.
    /// </remarks>
    /// <param name="document">The document.</param>
    /// <param name="exception">What went wrong.</param>
    /// <param name="token">The cancellation token.</param>
    public async Task RecordDocumentFailureAsync(EmbeddingDocument document, Exception exception, CancellationToken token)
    {
        // Whichever way it failed, trying cost its time. A mail may even fail before its text was read:
        this.readDocuments++;

        var dataSource = context.DataSource;
        switch (exception)
        {
            case ProviderRequestException providerFailure:
            {
                //
                // The provider said what went wrong and what the user can do about it. That
                // sentence is what goes into the status, together with the classification the UI
                // needs to offer the matching way out.
                //
                this.FailedDocuments++;
                this.failedAtProvider++;
                this.LastError = providerFailure.UserMessage;
                var failure = new DataSourceEmbeddingFailure(document.Key, providerFailure.UserMessage, DateTimeOffset.UtcNow, providerFailure.FailureReason, providerFailure.StatusCode, context.EmbeddingProvider.Name, DisplayName: document.DisplayName);
                this.failures.Add(failure);
                context.Pass.RecordFailure(document.Key, document.State.Fingerprint, failure);
                await context.ForgetPermanentFailureAsync(document.Key, token);
                await context.CleanupFailedDocumentAsync(document.Key, token);

                logger.LogWarning(
                    providerFailure,
                    "Failed to embed file '{FilePath}' for data source '{DataSourceName}' because the embedding provider '{EmbeddingProviderName}' failed. FailureReason={FailureReason}, StatusCode={StatusCode}.",
                    document.Key,
                    dataSource.Name,
                    context.EmbeddingProvider.Name,
                    providerFailure.FailureReason,
                    providerFailure.StatusCode);
                this.Publish(document.DisplayName);

                // Once per kind of failure and pass, not once per document or step:
                if (context.Pass.TryMarkReported(providerFailure.FailureReason))
                    await MessageBus.INSTANCE.SendError(new(AppIcons.PROVIDER_ERROR, providerFailure.UserMessage));

                break;
            }

            case FileExtractionException extractionFailure when extractionFailure.Code.IsPermanentIndexingFailure:
            {
                //
                // The document itself is why this failed, so trying it again changes nothing until
                // the document does. The reason is written into the index, and the fingerprint next
                // to it decides when to come back: an OCR run over a scanned PDF changes both size
                // and write time, which is exactly the moment the file deserves another attempt.
                // Meanwhile, a file indexed before can still be found by its last good version.
                //
                this.PermanentlySkippedDocuments++;
                var occurredAtUtc = DateTimeOffset.UtcNow;
                var indexingMessage = this.GetFailureMessage(extractionFailure.Code, document, extractionFailure.Message);
                this.failures.Add(new DataSourceEmbeddingFailure(document.Key, indexingMessage, occurredAtUtc, ExtractionCode: extractionFailure.Code, IsPermanent: true, DisplayName: document.DisplayName));
                context.Pass.Forget(document.Key);
                await context.CleanupFailedDocumentAsync(document.Key, token);

                var state = document.State;
                context.Manifest.PermanentFailures[state.AbsolutePath] = new PermanentIndexingFailureRecord(state.Fingerprint, extractionFailure.Code, indexingMessage, occurredAtUtc);
                await context.IndexStore.UpsertPermanentFailureAsync(
                    dataSource.Id,
                    new PermanentIndexingFailure(state.ParentFileId, state.AbsolutePath, state.Fingerprint, extractionFailure.Code, indexingMessage, occurredAtUtc),
                    token);

                logger.LogInformation(
                    extractionFailure,
                    "Skipping file '{FilePath}' of data source '{DataSourceName}' ({DataSourceId}) from now on because reading it failed for a reason which lies in the file. FailureCode={FailureCode}, MetadataHashPrefix={MetadataHashPrefix}.",
                    document.Key,
                    dataSource.Name,
                    dataSource.Id,
                    extractionFailure.Code,
                    ShortHash(state.Fingerprint));
                this.Publish(document.DisplayName);
                break;
            }

            default:
            {
                //
                // Everything which is not the provider's doing: a document which changed while it
                // was read, one which yielded no text, a vector store which refused to store. These
                // are about this one document, so they go into the list and not into a message
                // which would interrupt whatever the user is doing right now.
                //
                this.failedOtherwise++;
                this.RecordPassingFailure(document, exception is FileExtractionException extractionFailure ? extractionFailure.Code : FileExtractionErrorCode.NONE);
                await context.ForgetPermanentFailureAsync(document.Key, token);
                await context.CleanupFailedDocumentAsync(document.Key, token);

                //
                // Files change all the time, e.g., in a Git repository, so the log says it in one line.
                // A stack trace would only show where the run noticed the change:
                //
                if (exception is FileChangedException)
                    logger.LogWarning("File '{FilePath}' of data source '{DataSourceName}' ({DataSourceId}) changed while it was being indexed. The next run reads it again.", document.Key, dataSource.Name, dataSource.Id);
                else
                    logger.LogWarning(exception, "Failed to embed file '{FilePath}' for data source '{DataSourceName}'.", document.Key, dataSource.Name);

                this.Publish(document.DisplayName);
                break;
            }
        }
    }

    /// <summary>
    /// Counts a document which failed for a reason which may pass, and puts it into the list of failures.
    /// </summary>
    /// <param name="document">The document.</param>
    /// <param name="extractionCode">Why reading it failed, NONE when it was not about reading it.</param>
    private void RecordPassingFailure(EmbeddingDocument document, FileExtractionErrorCode extractionCode)
    {
        //
        // Deliberately not the message of the exception: that one is written for the log
        // file, in English, and repeats the path which the list shows anyway.
        //
        var failureMessage = this.GetFailureMessage(extractionCode, document);
        var failure = new DataSourceEmbeddingFailure(document.Key, failureMessage, DateTimeOffset.UtcNow, EmbeddingProviderName: context.EmbeddingProvider.Name, ExtractionCode: extractionCode, DisplayName: document.DisplayName);

        this.FailedDocuments++;
        this.LastError = failureMessage;
        this.failures.Add(failure);
        context.Pass.RecordFailure(document.Key, document.State.Fingerprint, failure);
    }

    /// <summary>
    /// Gives up a document which vanished while it was being read, without counting it as failed.
    /// </summary>
    /// <remarks>
    /// A file renamed, moved, or deleted meanwhile is no failure of the file, so the user hears
    /// nothing about it, and the pass does not leave it out. What the attempt left behind is sorted
    /// out as after a failure, cf. IndexedRunContext.CleanupFailedDocumentAsync, so a document
    /// indexed before keeps the version it had.
    /// </remarks>
    /// <param name="document">The document.</param>
    /// <param name="token">The cancellation token.</param>
    public async Task AbandonDocumentAsync(EmbeddingDocument document, CancellationToken token)
    {
        await context.CleanupFailedDocumentAsync(document.Key, token);
        this.Publish();
    }

    /// <summary>
    /// Whether the run did its share of the work, so other data sources get their turn.
    /// </summary>
    /// <remarks>
    /// Asked before every document which is about to be read. The clock starts with the first
    /// question, so every run reads at least one document. Counted are the documents which were
    /// read, whether indexing them worked or not, cf. RunShare.
    ///
    /// The share only ends a run between two documents. A document which takes longer than the
    /// whole share is read to its end, since its text arrives as a stream which cannot pick up where
    /// it stopped.
    /// </remarks>
    /// <param name="nowUtc">The current time, passed in so the share can be tested.</param>
    /// <returns>True when the run pauses now, cf. PauseRunAsync.</returns>
    public bool HasDoneItsShare(DateTimeOffset nowUtc)
    {
        var shareStartedUtc = context.StartShareClock(nowUtc);
        var share = context.Share;
        if (share.MaxDocuments is { } maxDocuments && this.readDocuments >= maxDocuments)
            return true;

        return nowUtc - shareStartedUtc >= share.MaxDuration;
    }

    /// <summary>
    /// Finishes the run: the collection is tidied up, the data source is marked as worked through,
    /// and the user interface learns how it went.
    /// </summary>
    /// <remarks>
    /// The hash is written last on purpose. It is what says that a run got through the whole data
    /// source, so a run which stops before this point leaves the data source marked as unfinished.
    /// </remarks>
    /// <param name="sourceHash">The hash of the data source as this run found it.</param>
    /// <param name="reason">Why the collection is optimized now, for the log.</param>
    /// <param name="token">The cancellation token.</param>
    public async Task CompleteRunAsync(string sourceHash, string reason, CancellationToken token)
    {
        this.LogChangedSinceListing();
        await this.StoreSourceHashAsync(sourceHash, reason, token);
        this.PublishCompletion();
    }

    /// <summary>
    /// Ends a run which did its share of the work before it got through the whole data source, keeping what it did for the next one.
    /// </summary>
    /// <remarks>
    /// A run hands on to another one unless it indexed nothing and every document it read failed at
    /// the embedding provider. Then the provider is most likely down, or refuses the API key, and
    /// every further run would fail the same way, one document after the other. Such a run is
    /// completed with its failures instead, and waits for the next time the data source is queued.
    /// Any other failure is about its document, which the pass skips from now on, so the next run
    /// gets further all the same.
    ///
    /// The hash is stored only when one is given. It then says that the index of the data source can
    /// be searched, not that the data source was worked through as a whole: that is what LastSyncUtc
    /// tells. Without it, a mailbox would stay out of every search for the hours its first sync
    /// takes. Without a hash, the stored one stays as it is, so a folder which is indexed for the
    /// first time stays out of every search until its index is complete.
    ///
    /// When the run carries on, the user interface learns nothing here. Whatever comes next tells
    /// it: the run being queued again, or the question the user has to answer first.
    /// </remarks>
    /// <param name="searchableSourceHash">The hash of the data source as this run found it, when its index may be searched before it is complete. Null otherwise.</param>
    /// <param name="reason">Why the run pauses, for the log.</param>
    /// <param name="token">The cancellation token.</param>
    /// <returns>MORE_TO_DO when another run carries on, or DONE when this one was completed instead.</returns>
    public async Task<IndexedRunOutcome> PauseRunAsync(string? searchableSourceHash, string reason, CancellationToken token)
    {
        this.LogChangedSinceListing();
        if (searchableSourceHash is null)
            await context.OptimizeCollectionIfNeededAsync(reason, token);
        else
            await this.StoreSourceHashAsync(searchableSourceHash, reason, token);

        //
        // Only what this run read counts. Documents which could not even be looked at fail in every
        // run, and would stop a folder with a single locked subfolder after every step. Neither do
        // documents which failed for a reason of their own: they are never read again anyway, and
        // never got as far as the provider.
        //
        if (this.IndexedDocuments > 0 || this.failedAtProvider is 0 || this.failedOtherwise > 0)
            return IndexedRunOutcome.MORE_TO_DO;

        logger.LogWarning(
            "Indexing data source '{DataSourceName}' ({DataSourceId}) stops without carrying on, since it indexed nothing and the embedding provider failed for all {FailedDocuments} document(s) it was sent.",
            context.DataSource.Name,
            context.DataSource.Id,
            this.failedAtProvider);

        this.PublishCompletion();
        return IndexedRunOutcome.DONE;
    }

    /// <summary>
    /// Tells the user interface how the data source stands as the index holds it, without a run.
    /// </summary>
    /// <remarks>
    /// For a data source which is not looked at right now, e.g. a mailbox while AI Studio starts:
    /// its server is asked nothing then. Nothing is written.
    /// </remarks>
    /// <param name="workedThrough">Whether a run got through the whole data source at some point, which decides between completed and idle.</param>
    public void PublishStoredState(bool workedThrough) =>
        context.PublishStatus(this.CreateStatus(workedThrough ? DataSourceEmbeddingState.COMPLETED : DataSourceEmbeddingState.IDLE, string.Empty, string.Empty, null, null));

    /// <summary>
    /// Ends a run which cannot go on, for a reason which is not about any one document.
    /// </summary>
    /// <remarks>
    /// E.g. the server of a mailbox which cannot be reached or refuses the sign-in, or a removal
    /// the user has to agree to first. Nothing is written: whatever the run indexed so far stays,
    /// and the data source keeps counting as not worked through, so the next run picks up where
    /// this one stopped.
    /// </remarks>
    /// <param name="message">Why the run stopped, and what the user can do about it.</param>
    /// <param name="attention">What the user has to decide, if anything.</param>
    /// <param name="pendingRemovalCount">The number of documents a held back removal asks about.</param>
    public void PublishRunFailure(string message, DataSourceAttention attention = DataSourceAttention.NONE, int? pendingRemovalCount = null)
    {
        this.LastError = message;
        this.failures.Add(new DataSourceEmbeddingFailure(context.DataSource.Name, message, DateTimeOffset.UtcNow));
        context.PublishStatus(this.CreateStatus(DataSourceEmbeddingState.FAILED, string.Empty, message, null, null, attention, pendingRemovalCount));
    }

    /// <summary>
    /// Ends a run which leaves the index of its data source as it is, since the files it would read
    /// are out of reach for now, through nobody's fault.
    /// </summary>
    /// <remarks>
    /// E.g. since the Git repository which holds the whole data source has another branch checked
    /// out than the index holds. Nothing is written, so the next run picks up from the state the
    /// index holds. Unlike a failure, nothing asks the user for attention: the data source shows
    /// as paused, with the reason, until a run finds the files again.
    /// </remarks>
    /// <param name="reason">Why the run left the index as it is.</param>
    /// <param name="repositories">The Git repositories of the data source, with those whose files are out of reach.</param>
    public void PublishPaused(DataSourceUpdatesPause reason, IReadOnlyList<DataSourceGitRepository> repositories) =>
        context.PublishStatus(this.CreateStatus(DataSourceEmbeddingState.PAUSED, string.Empty, string.Empty, null, null) with
        {
            PauseReason = reason,
            GitRepositories = repositories,
        });

    /// <summary>
    /// Stores what a run found about the data source as a whole, and tidies up the collection.
    /// </summary>
    /// <remarks>
    /// For a run which stops for a reason of its own and leaves an index which may be searched,
    /// e.g. the sync of a mailbox which waits for the user to agree to a removal. The user interface
    /// learns nothing here.
    /// </remarks>
    /// <param name="sourceHash">The hash of the data source as this run found it.</param>
    /// <param name="reason">Why the collection is optimized now, for the log.</param>
    /// <param name="token">The cancellation token.</param>
    public async Task StoreSourceHashAsync(string sourceHash, string reason, CancellationToken token)
    {
        context.Manifest.SourceHash = sourceHash;
        token.ThrowIfCancellationRequested();
        await context.OptimizeCollectionIfNeededAsync(reason, token);

        token.ThrowIfCancellationRequested();
        await context.IndexStore.UpdateDataSourceHashAsync(context.DataSource.Id, sourceHash, token);
        token.ThrowIfCancellationRequested();
    }

    /// <summary>
    /// Says in one line of the log which files the run left to the next one, cf. RecordChangedSinceListing.
    /// </summary>
    private void LogChangedSinceListing()
    {
        if (this.changedSinceListing is 0)
            return;

        logger.LogWarning(
            "Did not read {ChangedFiles} file(s) of data source '{DataSourceName}' ({DataSourceId}), since they changed after the run had listed them. The next run reads them. Examples: {Examples}",
            this.changedSinceListing,
            context.DataSource.Name,
            context.DataSource.Id,
            string.Join(", ", this.changedSinceListingExamples.Select(path => $"'{path}'")));
    }

    /// <summary>
    /// Tells the user interface that the run is over, and how it went.
    /// </summary>
    private void PublishCompletion()
    {
        //
        // Documents which were skipped for good do not make a run unsuccessful: nothing is left to
        // try, and a data source made of nothing but scanned images would otherwise ask for
        // attention forever.
        //
        var hasFailures = this.FailedDocuments > 0;
        var lastError = hasFailures
            ? string.IsNullOrWhiteSpace(this.LastError)
                ? context.DataSource is DataSourceMailbox
                    ? TB("Some mails could not be indexed. The list below says which ones and why.")
                    : TB("Some files could not be indexed. The list below says which ones and why.")
                : this.LastError
            : string.Empty;

        context.PublishStatus(this.CreateStatus(hasFailures ? DataSourceEmbeddingState.FAILED : DataSourceEmbeddingState.COMPLETED, string.Empty, lastError, null, null));
    }

    /// <summary>
    /// What the user reads about a document which could not be indexed.
    /// </summary>
    /// <remarks>
    /// A mail only ever fails as a whole: its text is not read from a file, and an attachment which
    /// cannot be read costs the mail nothing but that attachment. So one sentence serves every
    /// reason, and the log holds the details. The sentences about files would speak of a file, and
    /// of a change which never comes to a mail.
    /// </remarks>
    /// <param name="code">Why reading the document failed, NONE when it was not about reading it.</param>
    /// <param name="document">The document.</param>
    /// <param name="details">A localized explanation supplied by a specialized reader, when available.</param>
    /// <returns>The message, ready to show.</returns>
    private string GetFailureMessage(FileExtractionErrorCode code, EmbeddingDocument document, string? details = null)
    {
        if (context.DataSource is DataSourceMailbox)
            return string.Format(TB("The mail '{0}' could not be indexed. AI Studio tries again during the next sync."), document.DisplayName);

        if (code is FileExtractionErrorCode.MEDIA_PROCESSING_FAILED && !string.IsNullOrWhiteSpace(details))
        {
            return string.Format(
                TB("The media file '{0}' could not be processed, so it was not indexed. Reason: {1} AI Studio reads it again as soon as the file changes."),
                document.DisplayName,
                AsSentence(details));
        }

        return code.ToIndexingUserMessage(document.DisplayName);
    }

    /// <summary>
    /// Ends a reason with a full stop, so the sentence after it does not run into it.
    /// </summary>
    /// <remarks>
    /// Providers write their error messages as they like, often without a full stop at the end.
    /// </remarks>
    /// <param name="reason">The reason.</param>
    /// <returns>The reason, ending with a punctuation mark.</returns>
    internal static string AsSentence(string reason)
    {
        var sentence = reason.TrimEnd();
        return sentence.Length is 0 || sentence[^1] is '.' or '!' or '?' or '…' ? sentence : $"{sentence}.";
    }

    private DataSourceEmbeddingStatus CreateStatus(DataSourceEmbeddingState state, string currentDocument, string lastError, int? currentBlock, int? currentPage, DataSourceAttention attention = DataSourceAttention.NONE, int? pendingRemovalCount = null) => new(
        context.DataSource.Id,
        context.DataSource.Name,
        context.DataSource.Type,
        state,
        totalDocuments,
        this.DoneDocuments,
        this.FailedDocuments,
        currentDocument,
        lastError,
        this.failures.ToList(),
        this.PermanentlySkippedDocuments,
        currentBlock,
        currentPage,
        Attention: attention,
        PendingRemovalCount: pendingRemovalCount,
        LastSyncUtc: this.LastSyncUtc)
    {
        IgnoredFiles = this.ignoredFiles,
        FilePatternExclusions = this.filePatternExclusions,
        ExcludedFolders = this.excludedFolders,
        GitRepositories = this.gitRepositories,
    };
}
