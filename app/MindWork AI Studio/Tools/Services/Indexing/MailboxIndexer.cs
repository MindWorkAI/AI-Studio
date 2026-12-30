using System.Globalization;
using System.Security.Cryptography;
using System.Text;

using AIStudio.Settings;
using AIStudio.Settings.DataModel;
using AIStudio.Tools.Databases.IndexStore;
using AIStudio.Tools.Mail;
using AIStudio.Tools.PluginSystem;
using AIStudio.Tools.Security;

using static AIStudio.Tools.Services.Indexing.IndexingLogFormat;

namespace AIStudio.Tools.Services.Indexing;

/// <summary>
/// Indexes e-mail mailboxes on IMAP servers.
/// </summary>
/// <remarks>
/// A mail is a document under its content key, cf. MailContentKey, the same in every folder it lies
/// in. Where it lies is kept apart from it, as its locations: a mail which moves, or which the server
/// numbers anew, only changes its locations and is never embedded again.
///
/// A run signs in once and goes through the folders twice. The first pass asks every folder which
/// mails belong into the index and settles all which needs no text: the flags, and what is gone.
/// The second pass fetches the new mails, the newest first, links those the index holds already,
/// and reads and embeds the others. What is gone is removed only at the very end, after every folder
/// had its chance to link a mail which merely moved there. Even then, a mail is only orphaned, which
/// hides it from every search. It is deleted by a later run, should it not turn up again by then,
/// cf. MovedMailPeriod.
///
/// Most runs find nothing new in most folders. So a run asks first how each folder stands, and opens
/// only those which changed since the last one, cf. MailboxBaseline. About once an hour, and whenever
/// the user asks for a refresh, a run is a full pass and opens every folder.
///
/// A run does not close its connection but leaves it to a watch, which waits with it for changes
/// and asks for the next run, cf. MailboxWatch. That run goes on with the connection. So there is one
/// connection per mailbox, and only a run ever signs in, cf. RunAsync.
///
/// A run reads a limited number of mails, for a limited time, cf. Share, and leaves the rest to the
/// next run. The first sync of a large mailbox takes hours, and the other data sources wait in the
/// same queue. Nothing is removed before a run got through the whole mailbox, and a removal of a
/// large part of it waits for the user to agree, cf. IndexRemovalGuard.
///
/// Signing in is guarded, because every refused attempt brings an account closer to being locked.
/// A refused sign-in is stored, and no run signs in again until the user saves a new password,
/// tests the connection, or explicitly asks for another try. That this record can be read at all
/// rests on the index store being available, which the embedding service makes sure of before
/// every run.
///
/// Starting AI Studio asks no server anything: the run at startup shows what the index holds. Logs
/// name the mailbox by its id, never by a subject, an address, a folder, an attachment or what a
/// server answered. The one exception is what the server says it can do, cf.
/// MailServerCapabilitiesLog.
///
/// An organization may allow only its own mail servers, cf. MailServerPolicy. A mailbox on another
/// server is then not even signed in to, and its index stays as it is.
/// </remarks>
/// <param name="settingsManager">The settings, which say which mail servers the organization allows.</param>
/// <param name="rustService">The runtime, which holds the password in the OS keyring and reads the text of attachments.</param>
/// <param name="guardService">The prompt injection filter, which every mail passes before it is embedded.</param>
/// <param name="textChunker">Cuts the text of a mail into chunks.</param>
/// <param name="logger">The logger of the embedding service, so the log reads the same whoever writes it.</param>
internal sealed partial class MailboxIndexer(SettingsManager settingsManager, RustService rustService, PromptInjectionGuardService guardService, TextChunker textChunker, ILogger logger) : IIndexedSourceIndexer
{
    /// <summary>
    /// How many mails are fetched at once, before their text is read one after the other.
    /// </summary>
    private const int SUMMARY_BATCH_SIZE = 100;

    /// <summary>
    /// How often a mailbox is synced while AI Studio runs, whatever its server announces. It goes by
    /// the clock, so a computer which slept longer than this syncs right after waking up.
    /// </summary>
    /// <remarks>
    /// Within this time, the watch of a mailbox compares all folders at least once, so most of these
    /// syncs are left out, cf. RequestSyncIfNeededAsync.
    /// </remarks>
    private static readonly TimeSpan SYNC_INTERVAL = TimeSpan.FromMinutes(16);

    /// <summary>
    /// How long after the tracking started the mailboxes are synced for the first time. The run at
    /// startup asks no server anything, so this is the first sync after AI Studio started.
    /// </summary>
    private static readonly TimeSpan FIRST_SYNC_DELAY = TimeSpan.FromMinutes(1);

    private readonly IntervalRunRequester syncRequester = new(SYNC_INTERVAL, FIRST_SYNC_DELAY, DataSourceEmbeddingRefreshMode.INTERVAL_CHECK, logger);

    private readonly MailServerCapabilitiesLog capabilitiesLog = new(logger);

    private readonly MailboxWatches watches = new(new MailboxWatchTimings(SYNC_INTERVAL), logger);

    /// <summary>
    /// How long a mail without any location stays in the index, hidden from every search, before a run deletes it.
    /// </summary>
    /// <remarks>
    /// A mail on its way into another folder is gone from the one before it shows up in the other.
    /// The next run may follow within a minute, cf. MailboxWatch, and deleting the mail that soon
    /// would mean embedding it again. Only tests set another time.
    /// </remarks>
    internal TimeSpan MovedMailPeriod { get; init; } = SYNC_INTERVAL;

    private static string TB(string fallbackEN) => I18N.I.T(fallbackEN, typeof(MailboxIndexer).Namespace, nameof(MailboxIndexer));

    private static string TA(string fallbackEN) => I18N.I.TA(fallbackEN, typeof(MailboxIndexer).Namespace, nameof(MailboxIndexer));

    /// <summary>
    /// One folder after the first pass of a run.
    /// </summary>
    /// <param name="Folder">The folder as the server lists it.</param>
    /// <param name="StateBeforeOpening">What the server told about the folder before anything opened it, or null when it did not. The next run compares with it.</param>
    /// <param name="ServerState">How the folder stood on the server during the first pass.</param>
    /// <param name="StoredAtStart">The folder as the first pass stored it.</param>
    /// <param name="Plan">What is left to do in the folder.</param>
    /// <param name="IndexedUidCount">How many of its mails belong into the index.</param>
    /// <param name="StoredLocationCount">How many locations the index held in the folder before the run.</param>
    /// <param name="IsUnchanged">Whether the folder stands as it did when the last run got through it, so that this one did not open it.</param>
    private sealed record PlannedFolder(MailServerFolder Folder, MailFolderState? StateBeforeOpening, MailFolderState ServerState, MailFolderRecord StoredAtStart, MailFolderSyncPlan Plan, int IndexedUidCount, int StoredLocationCount, bool IsUnchanged);

    /// <summary>
    /// What a run found gone, once it got through the whole mailbox.
    /// </summary>
    /// <param name="GoneFolderPaths">The stored folders which no longer belong to the mailbox.</param>
    /// <param name="Count">How many locations would go, those of the gone folders included.</param>
    /// <param name="IndexedCount">How many locations the index held before the run.</param>
    private sealed record PlannedRemovals(IReadOnlyList<string> GoneFolderPaths, int Count, int IndexedCount);

    /// <summary>
    /// How a sync ended, and what it leaves to the watch.
    /// </summary>
    /// <param name="Outcome">How the run ended.</param>
    /// <param name="Watched">What the watch needs to go on with the connection, or null when nobody shall use the connection anymore.</param>
    private sealed record MailboxSyncResult(IndexedRunOutcome Outcome, WatchedMailbox? Watched);

    /// <inheritdoc />
    public bool Supports(IDataSourceBase dataSource) => dataSource is DataSourceMailbox;

    /// <inheritdoc />
    /// <remarks>
    /// Besides the time, a run reads at most 500 mails, whether embedding them works or not.
    /// Linking a mail the index holds already costs next to nothing, so only the time limits that.
    /// </remarks>
    public RunShare Share => new(RunShare.DEFAULT_DURATION, 500);

    /// <inheritdoc />
    public async Task<IndexedRunOutcome> ProcessAsync(IndexedRunContext context, DataSourceEmbeddingRefreshMode refreshMode, CancellationToken token)
    {
        if (context.DataSource is not DataSourceMailbox mailbox)
            throw new ArgumentException("The mailbox indexer reads mailboxes only.", nameof(context));

        //
        // A server the organization does not allow comes before everything else the mailbox might
        // wait for: no sign-in will be tried, so neither a refused one nor a held-back removal can
        // be dealt with. Checked at startup as well, which needs no server:
        //
        var policy = MailServerPolicy.Read(settingsManager);
        if (!policy.IsAllowed(mailbox.Host))
        {
            logger.LogInformation("Not connecting to mailbox '{MailboxId}' because the organization allows only its own mail servers, and this one is none of them.", mailbox.Id);
            await this.watches.EndAsync(mailbox.Id);
            (await this.CreateStoredStateProgressAsync(context, token)).PublishRunFailure(MailboxConnectionFailure.SERVER_NOT_ALLOWED.Description, DataSourceAttention.SERVER_NOT_ALLOWED);
            return IndexedRunOutcome.DONE;
        }

        if (refreshMode is DataSourceEmbeddingRefreshMode.STARTUP_HASH_CHECK)
        {
            logger.LogInformation("Showing the stored index of mailbox '{MailboxId}' without asking its server, since AI Studio is starting.", mailbox.Id);
            await this.PublishStoredStateAsync(context, token);
            return IndexedRunOutcome.DONE;
        }

        //
        // Only an explicit request of the user signs in despite a refused sign-in, and only once:
        // a retry on the embeddings page, or the repair of the index.
        //
        var authFailure = await context.IndexStore.GetMailboxAuthFailureAsync(mailbox.Id, token);
        if (authFailure is not null && refreshMode is not DataSourceEmbeddingRefreshMode.MANUAL_RETRY)
        {
            logger.LogInformation("Not signing in to mailbox '{MailboxId}' because the server refused a sign-in on {FailedAtUtc:O}, and nobody has dealt with that yet.", mailbox.Id, authFailure.FailedAtUtc);
            (await this.CreateStoredStateProgressAsync(context, token)).PublishRunFailure(GetAuthFailureMessage(authFailure), DataSourceAttention.AUTH_FAILED);
            return IndexedRunOutcome.DONE;
        }

        return await this.RunAsync(context, mailbox, refreshMode, () => this.SignInAsync(context, mailbox, policy, authFailure, token), token);
    }

    /// <summary>
    /// Syncs a mailbox over the connection the last run left, or over a new one, and leaves it to the watch afterward.
    /// </summary>
    /// <remarks>
    /// Nobody but the given function signs in, and it is asked once per run at most.
    /// </remarks>
    /// <param name="context">The run.</param>
    /// <param name="mailbox">The mailbox.</param>
    /// <param name="refreshMode">Why the run was asked for.</param>
    /// <param name="signInAsync">Makes a new connection. Null when that failed, which the user already hears about then.</param>
    /// <param name="token">The cancellation token.</param>
    /// <returns>How the run ended.</returns>
    internal async Task<IndexedRunOutcome> RunAsync(IndexedRunContext context, DataSourceMailbox mailbox, DataSourceEmbeddingRefreshMode refreshMode, Func<Task<ImapMailboxConnector?>> signInAsync, CancellationToken token)
    {
        ImapMailboxConnector? connector = null;
        if (refreshMode is DataSourceEmbeddingRefreshMode.HASH_CHECK or DataSourceEmbeddingRefreshMode.MANUAL_RETRY)
        {
            //
            // The user asked for this run, perhaps after saving a new password, which only a new
            // sign-in checks, or since the support wants to see the log:
            //
            await this.watches.EndAsync(mailbox.Id);
            this.watches.ForgetBreaks(mailbox.Id);
            this.capabilitiesLog.Repeat(mailbox.Id);
        }
        else
            connector = await this.watches.TakeAsync(mailbox, token);

        connector ??= await signInAsync();
        if (connector is null)
            return IndexedRunOutcome.DONE;

        WatchedMailbox? watched = null;
        try
        {
            (var outcome, watched) = await this.SyncAsync(context, mailbox, connector, refreshMode, token);
            return outcome;
        }
        finally
        {
            //
            // After a failure, nobody knows in which state the connection is. The next run makes a
            // new one:
            //
            if (watched is null)
                await connector.DisposeAsync();
            else
                await this.watches.KeepAsync(connector, watched);
        }
    }

    /// <summary>
    /// Signs in to a mailbox, in a single attempt.
    /// </summary>
    /// <param name="context">The run.</param>
    /// <param name="mailbox">The mailbox.</param>
    /// <param name="policy">Which mail servers the organization allows.</param>
    /// <param name="authFailure">The refused sign-in on record, or null when there is none.</param>
    /// <param name="token">The cancellation token.</param>
    /// <returns>The connection, or null when it failed. Then the status of the run says why.</returns>
    private async Task<ImapMailboxConnector?> SignInAsync(IndexedRunContext context, DataSourceMailbox mailbox, MailServerPolicy policy, MailboxAuthFailure? authFailure, CancellationToken token)
    {
        var password = await this.ReadPasswordAsync(mailbox);
        if (password is null)
        {
            (await this.CreateStoredStateProgressAsync(context, token)).PublishRunFailure(TA("The password of the mailbox could not be read from the operating system. Please enter it again in the settings of the mailbox."));
            return null;
        }

        var connector = new ImapMailboxConnector(this.capabilitiesLog);
        var isReady = false;
        try
        {
            await connector.ConnectAsync(mailbox, password, policy, token);
            this.syncRequester.RecordServerReached(mailbox.Id);
            if (authFailure is not null)
            {
                logger.LogInformation("Signing in to mailbox '{MailboxId}' worked again, so the refused sign-in on record is cleared.", mailbox.Id);
                await context.IndexStore.ClearMailboxAuthFailureAsync(mailbox.Id, token);
            }

            isReady = true;
            return connector;
        }
        catch (MailboxConnectionException e)
        {
            logger.LogWarning("Signing in to mailbox '{MailboxId}' failed: {Failure} ({ExceptionType}).", mailbox.Id, e.Failure, e.InnerException?.GetType().Name ?? "no inner exception");
            this.RecordConnectionFailure(mailbox.Id, e.Failure);

            //
            // The connections before broke since the network was down, and not since the server or a
            // router ends every connection after a while:
            //
            if (e.Failure is MailboxConnectionFailure.NETWORK_UNAVAILABLE)
                this.watches.ForgetBreaks(mailbox.Id);

            var progress = await this.CreateStoredStateProgressAsync(context, token);

            //
            // A network which is down says nothing about the password, so only a refusal is
            // recorded. From now on, no run signs in on its own anymore, not even after a restart.
            //
            if (e.Failure is MailboxConnectionFailure.AUTHENTICATION_FAILED)
            {
                var failure = MailboxAuthFailure.FromServerAnswer(e.InnerException?.Message ?? string.Empty);
                await context.IndexStore.UpsertMailboxAuthFailureAsync(mailbox.Id, failure, token);
                progress.PublishRunFailure(GetAuthFailureMessage(failure), DataSourceAttention.AUTH_FAILED);
            }
            else
                progress.PublishRunFailure(e.Failure.Description, e.Failure is MailboxConnectionFailure.SERVER_NOT_ALLOWED ? DataSourceAttention.SERVER_NOT_ALLOWED : DataSourceAttention.NONE);

            return null;
        }
        finally
        {
            if (!isReady)
                await connector.DisposeAsync();
        }
    }

    #region Implementation of IIndexedSourceIndexer's tracking

    /// <inheritdoc />
    /// <remarks>
    /// After its first sync, a watch notices what changes in a mailbox, as far as its server tells, cf.
    /// MailboxWatch. Every mailbox is also synced at an interval, cf. SYNC_INTERVAL, unless its watch
    /// knows that there is nothing to find, and one whose server was out of reach is tried again soon.
    /// A mailbox whose sign-in failed is left out by the embedding service, and it would not sign in
    /// anyway.
    /// </remarks>
    public void TrackChanges(IReadOnlyCollection<IIndexedDataSource> dataSources, Func<string, DataSourceEmbeddingRefreshMode, Task> requestRun, Action<string, DateTimeOffset> reportUpToDate)
    {
        this.syncRequester.Track(dataSources, (mailboxId, refreshMode) => this.RequestSyncIfNeededAsync(mailboxId, refreshMode, requestRun));
        this.watches.Track(dataSources.Select(dataSource => dataSource.Id), new MailboxWatchCallbacks(
            host => MailServerPolicy.Read(settingsManager).IsAllowed(host),
            requestRun,
            (mailboxId, upToDateUtc) =>
            {
                this.upToDateTimes[mailboxId] = upToDateUtc;
                reportUpToDate(mailboxId, upToDateUtc);
            },
            this.syncRequester.RecordServerOutOfReach));
    }

    /// <summary>
    /// Asks for a sync at the interval, unless the watch of the mailbox knows that it would find nothing.
    /// </summary>
    internal Task RequestSyncIfNeededAsync(string mailboxId, DataSourceEmbeddingRefreshMode refreshMode, Func<string, DataSourceEmbeddingRefreshMode, Task> requestRun)
    {
        if (!this.watches.IsUpToDate(mailboxId, DateTimeOffset.UtcNow))
            return requestRun(mailboxId, refreshMode);

        logger.LogDebug("Leaving out the regular sync of mailbox '{MailboxId}', since nothing changed on its server.", mailboxId);
        return Task.CompletedTask;
    }

    /// <inheritdoc />
    public void StopTracking(string dataSourceId)
    {
        this.syncRequester.Stop(dataSourceId);
        this.watches.Stop(dataSourceId);
        this.baselines.TryRemove(dataSourceId, out _);
        this.upToDateTimes.TryRemove(dataSourceId, out _);
    }

    /// <inheritdoc />
    public void StopTrackingAll()
    {
        this.syncRequester.StopAll();
        this.watches.StopAll();
        this.baselines.Clear();
        this.upToDateTimes.Clear();
    }

    /// <inheritdoc />
    public bool CannotWatch(string dataSourceId) => false;

    /// <inheritdoc />
    public void Dispose()
    {
        this.syncRequester.Dispose();
        this.watches.StopAll();
    }

    #endregion

    /// <summary>
    /// Works through the folders of a mailbox, once the connector is signed in.
    /// </summary>
    /// <param name="context">The run.</param>
    /// <param name="mailbox">The mailbox.</param>
    /// <param name="connector">The connection to its server.</param>
    /// <param name="refreshMode">Why the run was asked for.</param>
    /// <param name="token">The cancellation token.</param>
    /// <returns>How the run ended, and what it leaves to the watch.</returns>
    private async Task<MailboxSyncResult> SyncAsync(IndexedRunContext context, DataSourceMailbox mailbox, ImapMailboxConnector connector, DataSourceEmbeddingRefreshMode refreshMode, CancellationToken token)
    {
        var runStartedUtc = DateTimeOffset.UtcNow;
        var baselineScope = MailboxBaselineScope.Of(mailbox, context.Pass.RunSignature.EmbeddingSignature);
        var baseline = this.TakeBaseline(mailbox.Id, refreshMode, baselineScope, runStartedUtc);
        DocumentRunProgress? progress = null;

        try
        {
            var selection = MailFolderSelection.Select(await connector.GetFoldersAsync(true, token), mailbox.RootFolder, mailbox.IncludeSentAndDrafts);
            if (!selection.RootFolderFound)
            {
                //
                // Never the same as an empty mailbox. Read that way, renaming a folder on the server
                // would remove every mail from the index, and embedding them again costs hours.
                //
                logger.LogWarning("The server no longer lists the root folder of mailbox '{MailboxId}'. The sync stops, and nothing is removed from the index.", mailbox.Id);
                (await this.CreateStoredStateProgressAsync(context, token)).PublishRunFailure(string.Format(TA("The server no longer lists the folder '{0}' to which this mailbox is limited. Perhaps it was renamed or deleted. Nothing was removed from the index. Rename the folder back on the server, or add the mailbox anew."), mailbox.RootFolder));
                return new(IndexedRunOutcome.DONE, null);
            }

            var syncState = await context.IndexStore.GetMailboxSyncStateAsync(mailbox.Id, token);
            var storedFolders = (await context.IndexStore.GetMailFoldersAsync(mailbox.Id, token)).ToDictionary(folder => folder.Path, StringComparer.Ordinal);
            var plannedFolders = await this.PlanFoldersAsync(context, mailbox, connector, selection, storedFolders, baseline, token);
            this.LogPlan(mailbox.Id, plannedFolders, baseline is null);

            //
            // Counted by location: a mail which lies in two folders counts twice, as it does on the
            // server. Telling the mails apart would mean fetching every one of them.
            //
            progress = new DocumentRunProgress(context, plannedFolders.Sum(folder => folder.IndexedUidCount), 0, string.Empty, [], logger)
            {
                LastSyncUtc = this.GetLastSyncUtc(mailbox.Id, syncState),
            };

            progress.RecordUnchanged(plannedFolders.Sum(folder => folder.Plan.KeptUids.Count));
            progress.Publish();

            var encounteredKeys = new HashSet<string>(StringComparer.Ordinal);
            var workedThrough = true;
            foreach (var folder in plannedFolders)
            {
                if (await this.SyncNewMailsAsync(context, mailbox, connector, folder, progress, encounteredKeys, token))
                    continue;

                workedThrough = false;
                break;
            }

            //
            // Whatever cannot be read in a folder nothing opened is still there, and the user still
            // sees why. A full pass comes across all of it by itself:
            //
            if (baseline is not null)
                foreach (var (key, failure) in context.Manifest.PermanentFailures.Where(entry => !encounteredKeys.Contains(entry.Key)))
                    progress.RecordStillUnreadable(key, failure);

            var sourceHash = BuildSourceHash(plannedFolders);
            if (!workedThrough)
            {
                var outcome = await this.PauseAsync(mailbox, progress, sourceHash, refreshMode, token);
                return new(outcome, CreateWatched(null, outcome is IndexedRunOutcome.MORE_TO_DO));
            }

            //
            // Every folder is through, so what is gone can be told now: a mail missing from one
            // folder had its chance to turn up in another.
            //
            var removals = await CollectRemovalsAsync(context, mailbox, plannedFolders, storedFolders.Keys, token);
            var approvedRemovalCount = syncState.PendingRemovalApprovedUtc is null ? null : syncState.PendingRemovalCount;
            if (IndexRemovalGuard.Decide(removals.IndexedCount, removals.Count, approvedRemovalCount) is IndexRemovalDecision.HOLD_BACK)
            {
                logger.LogWarning("Syncing mailbox '{MailboxId}' would remove {RemovalCount} of {IndexedCount} location(s) from the index at once. The removal waits for the user to agree.", mailbox.Id, removals.Count, removals.IndexedCount);
                await context.IndexStore.HoldBackMailRemovalAsync(mailbox.Id, removals.Count, token);
                await progress.StoreSourceHashAsync(sourceHash, "mailbox sync waits for a removal to be approved", token);
                progress.PublishRunFailure(GetRemovalMessage(removals.Count), DataSourceAttention.MASS_REMOVAL_PENDING, removals.Count);
                return new(IndexedRunOutcome.DONE, CreateWatched(null, false));
            }

            var deletedMails = await this.ApplyRemovalsAsync(context, mailbox, plannedFolders, removals, runStartedUtc, token);

            //
            // Only a full pass comes across every mail which belongs into the index. After a partial
            // one, a mail which did not turn up may as well lie in a folder nothing opened:
            //
            if (baseline is null)
            {
                await ForgetVanishedFailuresAsync(context, encounteredKeys, token);
                await ForgetVanishedAttemptsAsync(context, encounteredKeys, token);
            }

            var completedUtc = DateTimeOffset.UtcNow;
            await context.IndexStore.CompleteMailboxSyncAsync(mailbox.Id, completedUtc, token);
            progress.LastSyncUtc = completedUtc;

            await progress.CompleteRunAsync(sourceHash, "mailbox sync finished", token);
            var nextBaseline = this.KeepBaseline(mailbox.Id, baselineScope, baseline?.LastFullPassUtc ?? runStartedUtc, plannedFolders, progress);
            logger.LogInformation(
                "Finished syncing mailbox '{MailboxId}'. RefreshMode={RefreshMode}, FullPass={IsFullPass}, Folders={FolderCount}, OpenedFolders={OpenedFolderCount}, Embedded={EmbeddedMails}, LinkedOrUnchanged={UnchangedMails}, PermanentlySkipped={PermanentlySkippedMails}, Failed={FailedMails}, RemovedLocations={RemovedLocations}, Deleted={DeletedMails}, SourceHashPrefix={SourceHashPrefix}.",
                mailbox.Id,
                refreshMode,
                baseline is null,
                plannedFolders.Count,
                plannedFolders.Count(folder => !folder.IsUnchanged),
                progress.IndexedDocuments,
                progress.UnchangedDocuments,
                progress.PermanentlySkippedDocuments,
                progress.FailedDocuments,
                removals.Count,
                deletedMails,
                ShortHash(sourceHash));

            return new(IndexedRunOutcome.DONE, CreateWatched(nextBaseline, false));

            // Without a folder, there is nothing to watch:
            WatchedMailbox? CreateWatched(MailboxBaseline? leftBaseline, bool hasMoreToDo) => selection.FindFolderToWatch(mailbox.RootFolder) is { } folderToWatch
                ? new(mailbox, folderToWatch.FullName, leftBaseline, runStartedUtc, hasMoreToDo)
                : null;
        }
        catch (MailboxConnectionException e)
        {
            //
            // Nothing was removed yet, since that happens at the very end. What this run indexed
            // stays, and the next run picks up from there.
            //
            logger.LogWarning("Syncing mailbox '{MailboxId}' stopped: {Failure} ({ExceptionType}). What was indexed so far stays.", mailbox.Id, e.Failure, e.InnerException?.GetType().Name ?? "no inner exception");
            this.RecordConnectionFailure(mailbox.Id, e.Failure);
            await context.OptimizeCollectionIfNeededAsync("mailbox sync stopped", token);
            progress ??= await this.CreateStoredStateProgressAsync(context, token);
            progress.PublishRunFailure(e.Failure.Description);
            return new(IndexedRunOutcome.DONE, null);
        }
    }

    /// <summary>
    /// Tells the sync requester whether a failed connection reached the server at all.
    /// </summary>
    /// <remarks>
    /// A server out of reach is tried again soon, since a VPN tunnel is often up only a little
    /// later. A server which answered, even with a refusal, waits for the next round; settings
    /// which never let a connection start, and a server the organization does not allow, say
    /// nothing about the server.
    /// </remarks>
    /// <param name="mailboxId">The id of the mailbox.</param>
    /// <param name="failure">Why the connection failed.</param>
    private void RecordConnectionFailure(string mailboxId, MailboxConnectionFailure failure)
    {
        if (failure is MailboxConnectionFailure.NETWORK_UNAVAILABLE)
            this.syncRequester.RecordServerOutOfReach(mailboxId);
        else if (failure is not (MailboxConnectionFailure.INVALID_SETTINGS or MailboxConnectionFailure.SERVER_NOT_ALLOWED))
            this.syncRequester.RecordServerReached(mailboxId);
    }

    /// <summary>
    /// Ends a run which did its share of the work before it got through the mailbox.
    /// </summary>
    /// <remarks>
    /// The hash goes along, so the mails indexed so far can be searched right away. Whether another
    /// run carries on is decided by DocumentRunProgress.PauseRunAsync, the same for every kind of
    /// data source.
    /// </remarks>
    private async Task<IndexedRunOutcome> PauseAsync(DataSourceMailbox mailbox, DocumentRunProgress progress, string sourceHash, DataSourceEmbeddingRefreshMode refreshMode, CancellationToken token)
    {
        var outcome = await progress.PauseRunAsync(sourceHash, "mailbox sync paused", token);
        if (outcome is not IndexedRunOutcome.MORE_TO_DO)
            return outcome;

        logger.LogInformation(
            "Syncing mailbox '{MailboxId}' carries on in another run. RefreshMode={RefreshMode}, Embedded={EmbeddedMails}, Failed={FailedMails}, Done={DoneMails}/{TotalMails}.",
            mailbox.Id,
            refreshMode,
            progress.IndexedDocuments,
            progress.FailedDocuments,
            progress.DoneDocuments,
            progress.TotalDocuments);

        return IndexedRunOutcome.MORE_TO_DO;
    }

    /// <summary>
    /// The first pass: finds out what there is to do in every folder, and settles all of it which needs no text.
    /// </summary>
    /// <remarks>
    /// How a folder stands is asked before the folder is opened. A mail which arrives in between is
    /// then found by this run, and makes the next one open the folder once more without need, while
    /// the other way round, it would stay unseen until the next full pass.
    /// </remarks>
    private async Task<IReadOnlyList<PlannedFolder>> PlanFoldersAsync(IndexedRunContext context, DataSourceMailbox mailbox, ImapMailboxConnector connector, MailFolderSelection selection, IReadOnlyDictionary<string, MailFolderRecord> storedFolders, MailboxBaseline? baseline, CancellationToken token)
    {
        var receivedSince = mailbox.MaxAge.GetReceivedSince(DateTimeOffset.UtcNow);
        var plannedFolders = new List<PlannedFolder>(selection.Folders.Count);
        foreach (var folder in selection.Folders)
        {
            token.ThrowIfCancellationRequested();

            var stateBeforeOpening = folder.State ?? await connector.GetFolderStateAsync(folder.FullName, token);
            var storedFolder = storedFolders.GetValueOrDefault(folder.FullName);
            var storedLocations = await context.IndexStore.GetMailLocationsAsync(mailbox.Id, folder.FullName, token);
            if (stateBeforeOpening is not null && storedFolder is not null && baseline?.FindUnchanged(folder, stateBeforeOpening, storedFolder) is { } folderBaseline)
            {
                plannedFolders.Add(new(folder, stateBeforeOpening, stateBeforeOpening, storedFolder, MailFolderSyncPlan.KeepAll(storedLocations), folderBaseline.IndexedMailCount, storedLocations.Count, true));
                continue;
            }

            var serverState = await connector.OpenFolderAsync(folder.FullName, token);
            var indexedUids = await connector.SearchIndexedMailsAsync(MailFolderSelection.GetReceivedSince(folder, receivedSince), token);
            var plan = MailFolderSyncPlan.Create(storedFolder, storedLocations, serverState, indexedUids);

            //
            // Stored before anything else happens in the folder: a new UIDVALIDITY drops the stored
            // locations, and it has to do so before the first location under it is linked. Where
            // the last complete pass got to stays until this pass is complete as well.
            //
            var storedAtStart = new MailFolderRecord(
                folder.FullName,
                folder.SpecialUse,
                serverState.UidValidity,
                plan.UidValidityChanged ? null : storedFolder?.UidNext,
                plan.UidValidityChanged ? null : storedFolder?.HighestModSeq,
                serverState.MessageCount,
                serverState.UnseenCount,
                storedFolder?.InitialSyncCompletedUtc);

            await context.IndexStore.UpsertMailFolderAsync(mailbox.Id, storedAtStart, token);
            if (plan.UidValidityChanged)
                logger.LogInformation("The server numbered folder {FolderNumber} of mailbox '{MailboxId}' anew. Its mails are linked again by their keys, without embedding them again.", plannedFolders.Count + 1, mailbox.Id);

            if (plan.ChecksFlags)
            {
                var fetchedFlags = await connector.FetchFlagsAsync(plan.KeptUids, plan.FlagsChangedSinceModSeq, token);
                await context.IndexStore.UpdateMailFlagsAsync(mailbox.Id, folder.FullName, MailFolderSyncPlan.GetChangedFlags(storedLocations, fetchedFlags), token);
            }

            plannedFolders.Add(new(folder, stateBeforeOpening, serverState, storedAtStart, plan, indexedUids.Count, storedLocations.Count, false));
        }

        return plannedFolders;
    }

    /// <summary>
    /// The second pass through one folder: links or indexes the mails the index does not hold there yet.
    /// </summary>
    /// <returns>True when the folder is through, false when the run did its share of the work before.</returns>
    private async Task<bool> SyncNewMailsAsync(IndexedRunContext context, DataSourceMailbox mailbox, ImapMailboxConnector connector, PlannedFolder folder, DocumentRunProgress progress, ISet<string> encounteredKeys, CancellationToken token)
    {
        // Nothing to do, and the index knows already how far it got here:
        if (folder.IsUnchanged)
            return true;

        if (folder.Plan.NewUids.Count > 0)
        {
            //
            // The server may have numbered the folder anew since the first pass. Its UIDs would
            // name other mails then, so the folder waits for the next run, which notices it.
            //
            var serverState = await connector.OpenFolderAsync(folder.Folder.FullName, token);
            if (serverState.UidValidity != folder.ServerState.UidValidity)
            {
                logger.LogInformation("The server numbered a folder of mailbox '{MailboxId}' anew during the sync. The folder is synced during the next run.", mailbox.Id);
                return true;
            }

            foreach (var uidBatch in folder.Plan.NewUids.Chunk(SUMMARY_BATCH_SIZE))
            {
                token.ThrowIfCancellationRequested();
                if (progress.HasDoneItsShare(DateTimeOffset.UtcNow))
                    return false;

                var summaries = await connector.FetchSummariesAsync(uidBatch, token);
                foreach (var summary in summaries.OrderByDescending(summary => summary.UniqueId.Id))
                {
                    if (progress.HasDoneItsShare(DateTimeOffset.UtcNow))
                        return false;

                    await this.SyncNewMailAsync(context, mailbox, connector, folder.Folder.FullName, summary, progress, encounteredKeys, token);
                }
            }
        }

        //
        // The folder is through. From now on, only what changed after the first pass of this run
        // needs to be asked about.
        //
        await context.IndexStore.UpsertMailFolderAsync(mailbox.Id, folder.StoredAtStart with
        {
            UidNext = folder.ServerState.UidNext,
            HighestModSeq = folder.ServerState.HighestModSeq,
            InitialSyncCompletedUtc = folder.StoredAtStart.InitialSyncCompletedUtc ?? DateTimeOffset.UtcNow,
        }, token);

        return true;
    }

    /// <summary>
    /// Works out what a run which got through the whole mailbox would remove.
    /// </summary>
    /// <remarks>
    /// Counted by location, as during the run. A mail which lies in two folders and leaves both
    /// counts twice, so the user is asked rather too often than too rarely.
    /// </remarks>
    private static async Task<PlannedRemovals> CollectRemovalsAsync(IndexedRunContext context, DataSourceMailbox mailbox, IReadOnlyList<PlannedFolder> plannedFolders, IEnumerable<string> storedFolderPaths, CancellationToken token)
    {
        // Folders which the server no longer lists, or which the sync no longer selects, e.g. since the mailbox no longer includes sent mails and drafts:
        var plannedPaths = plannedFolders.Select(folder => folder.Folder.FullName).ToHashSet(StringComparer.Ordinal);
        var goneFolderPaths = storedFolderPaths.Where(path => !plannedPaths.Contains(path)).ToList();

        var goneFolderLocationCount = 0;
        foreach (var folderPath in goneFolderPaths)
            goneFolderLocationCount += (await context.IndexStore.GetMailLocationsAsync(mailbox.Id, folderPath, token)).Count;

        return new(
            goneFolderPaths,
            plannedFolders.Sum(folder => folder.Plan.GoneUids.Count) + goneFolderLocationCount,
            plannedFolders.Sum(folder => folder.StoredLocationCount) + goneFolderLocationCount);
    }

    /// <summary>
    /// Forgets what is gone from the server, now that every folder had its chance to link a mail which only moved.
    /// </summary>
    /// <returns>How many mails were deleted from the index, which lost their last location before this run, cf. MovedMailPeriod.</returns>
    private async Task<int> ApplyRemovalsAsync(IndexedRunContext context, DataSourceMailbox mailbox, IReadOnlyList<PlannedFolder> plannedFolders, PlannedRemovals removals, DateTimeOffset runStartedUtc, CancellationToken token)
    {
        foreach (var folder in plannedFolders.Where(folder => folder.Plan.GoneUids.Count > 0))
            await context.IndexStore.RemoveMailLocationsAsync(mailbox.Id, folder.Folder.FullName, folder.Plan.GoneUids, token);

        foreach (var folderPath in removals.GoneFolderPaths)
            await context.IndexStore.DeleteMailFolderAsync(mailbox.Id, folderPath, token);

        //
        // A mail which lost its last location a moment ago may turn up again, e.g. when it was moved
        // into a folder this run had already been through:
        //
        var orphanedKeys = await context.IndexStore.GetOrphanedMailsAsync(mailbox.Id, runStartedUtc - this.MovedMailPeriod, token);
        foreach (var key in orphanedKeys)
        {
            token.ThrowIfCancellationRequested();
            await context.DeleteDocumentPointsAsync(key, token);
            await context.IndexStore.DeleteFileAsync(mailbox.Id, key, token);
            context.Manifest.Files.Remove(key);
        }

        return orphanedKeys.Count;
    }

    /// <summary>
    /// Forgets the marks of mails skipped for good which did not turn up during this run.
    /// </summary>
    /// <remarks>
    /// Such a mail never gets a location, so every run comes across it among the new mails, for as
    /// long as it belongs into the index. One which did not turn up is gone, and its mark would stay
    /// forever.
    /// </remarks>
    private static async Task ForgetVanishedFailuresAsync(IndexedRunContext context, IReadOnlySet<string> encounteredKeys, CancellationToken token)
    {
        foreach (var key in context.Manifest.PermanentFailures.Keys.Where(key => !encounteredKeys.Contains(key)).ToList())
            await context.ForgetPermanentFailureAsync(key, token);
    }

    /// <summary>
    /// Removes what failed attempts kept of mails which did not turn up during this run.
    /// </summary>
    /// <remarks>
    /// An attempt which failed at the embedding provider keeps its vectors for the next one, under a
    /// row without chunks, cf. IndexedRunContext.CleanupFailedDocumentAsync. Such a mail has no
    /// location yet, so every run comes across it among the new mails, for as long as it belongs
    /// into the index. One which did not turn up is gone, and what its attempt kept would stay
    /// forever, hidden from every search, but asked about before each one.
    /// </remarks>
    private static async Task ForgetVanishedAttemptsAsync(IndexedRunContext context, IReadOnlySet<string> encounteredKeys, CancellationToken token)
    {
        foreach (var key in context.Manifest.UnfinishedFiles.Where(key => !encounteredKeys.Contains(key)).ToList())
        {
            token.ThrowIfCancellationRequested();
            await context.DeleteDocumentPointsAsync(key, token);
            await context.IndexStore.DeleteFileAsync(context.DataSource.Id, key, token);
            context.Manifest.UnfinishedFiles.Remove(key);
        }
    }

    /// <summary>
    /// Tells the user interface how the mailbox stands, from the index alone.
    /// </summary>
    /// <remarks>
    /// A refused sign-in and a removal held back are stored, so they are shown again after a
    /// restart, before any server is asked.
    /// </remarks>
    private async Task PublishStoredStateAsync(IndexedRunContext context, CancellationToken token)
    {
        var dataSourceId = context.DataSource.Id;
        var progress = await this.CreateStoredStateProgressAsync(context, token);
        if (await context.IndexStore.GetMailboxAuthFailureAsync(dataSourceId, token) is { } authFailure)
        {
            progress.PublishRunFailure(GetAuthFailureMessage(authFailure), DataSourceAttention.AUTH_FAILED);
            return;
        }

        var syncState = await context.IndexStore.GetMailboxSyncStateAsync(dataSourceId, token);
        if (syncState is { PendingRemovalCount: { } pendingRemovalCount, PendingRemovalApprovedUtc: null })
        {
            progress.PublishRunFailure(GetRemovalMessage(pendingRemovalCount), DataSourceAttention.MASS_REMOVAL_PENDING, pendingRemovalCount);
            return;
        }

        progress.PublishStoredState(syncState.LastSyncCompletedUtc is not null);
    }

    /// <inheritdoc />
    /// <remarks>
    /// Counted by location, as during a run, cf. SyncAsync.
    /// </remarks>
    public async Task<int> CountStoredDocumentsAsync(IndexStoreClient indexStore, string dataSourceId, DataSourceEmbeddingManifest manifest, CancellationToken token)
    {
        var locationCount = 0;
        foreach (var folder in await indexStore.GetMailFoldersAsync(dataSourceId, token))
            locationCount += (await indexStore.GetMailLocationsAsync(dataSourceId, folder.Path, token)).Count;

        return locationCount;
    }

    /// <inheritdoc />
    public Task<IReadOnlyList<DataSourceGitRepository>> DescribeStoredGitRepositoriesAsync(IndexStoreClient indexStore, IIndexedDataSource dataSource, CancellationToken token) => Task.FromResult<IReadOnlyList<DataSourceGitRepository>>([]);

    /// <inheritdoc />
    /// <remarks>
    /// Stored next to the sync state, so that the agreement outlasts a restart, as the held back
    /// removal does. The sync which carries the removal out signs in like any other, so a recorded
    /// sign-in failure still keeps it from the server.
    /// </remarks>
    public Task<bool> ApprovePendingRemovalAsync(IndexStoreClient indexStore, string dataSourceId, int removalCount, CancellationToken token) =>
        indexStore.ApprovePendingMailRemovalAsync(dataSourceId, removalCount, token);

    /// <summary>
    /// Counts what the index holds of a mailbox, for a status which comes without a run.
    /// </summary>
    private async Task<DocumentRunProgress> CreateStoredStateProgressAsync(IndexedRunContext context, CancellationToken token)
    {
        var dataSourceId = context.DataSource.Id;
        var locationCount = await this.CountStoredDocumentsAsync(context.IndexStore, dataSourceId, context.Manifest, token);
        var progress = DocumentRunProgress.FromStoredState(context, locationCount, logger);
        progress.LastSyncUtc = this.GetLastSyncUtc(dataSourceId, await context.IndexStore.GetMailboxSyncStateAsync(dataSourceId, token));
        return progress;
    }

    private async Task<string?> ReadPasswordAsync(DataSourceMailbox mailbox)
    {
        var requestedSecret = await rustService.GetSecret(mailbox, SecretStoreType.DATA_SOURCE, isTrying: true);
        if (requestedSecret.Success)
            return await requestedSecret.Secret.Decrypt(Program.ENCRYPTION);

        logger.LogWarning("Could not read the password of mailbox '{MailboxId}' from the OS keyring.", mailbox.Id);
        return null;
    }

    private static string GetAuthFailureMessage(MailboxAuthFailure failure) => string.Format(
        TA("Signing in to the mailbox failed on {0}. Presumably your password changed. AI Studio does not try again on its own, so that your account is not locked. Please enter your current password in the settings of the mailbox."),
        failure.FailedAtUtc.ToLocalTime().ToString("g", I18N.I.Culture));

    private static string GetRemovalMessage(int removalCount) => string.Format(
        TA("This sync would remove {0} mails from the index of AI Studio at once, so it waits for you to agree. On the server, the mails stay as they are. Should they come back later, e.g. because you choose a larger period again, they have to be embedded anew, which takes time and, with a cloud provider, money."),
        removalCount.CompactCount());

    /// <summary>
    /// Hashes how the folders of a mailbox stood on the server when a run worked through them.
    /// </summary>
    /// <remarks>
    /// Nothing compares it to decide what to do, since every run asks the server anyway. It says
    /// that the index of the mailbox can be searched, cf. DocumentRunProgress.PauseRunAsync.
    /// </remarks>
    private static string BuildSourceHash(IReadOnlyList<PlannedFolder> plannedFolders)
    {
        var source = new StringBuilder("mailbox");
        foreach (var folder in plannedFolders)
        {
            var state = folder.ServerState;
            source.Append('\n').Append(string.Create(CultureInfo.InvariantCulture, $"{folder.Folder.FullName}|{state.UidValidity}|{state.UidNext}|{state.HighestModSeq}|{state.MessageCount}"));
        }

        return Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(source.ToString())));
    }
}