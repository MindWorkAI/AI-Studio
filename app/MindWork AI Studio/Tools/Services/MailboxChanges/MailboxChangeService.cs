using System.Collections.Concurrent;
using System.Diagnostics;

using AIStudio.Settings.DataModel;
using AIStudio.Tools.Databases;
using AIStudio.Tools.Databases.IndexStore;
using AIStudio.Tools.Databases.ProvenanceStore;
using AIStudio.Tools.Services.Indexing;

namespace AIStudio.Tools.Services.MailboxChanges;

/// <summary>
/// Changes mails in mailboxes on behalf of a chat, and lets the user undo it.
/// </summary>
/// <remarks>
/// Everything which changes a mail goes through here, one batch at a time, cf. MailboxChangeRun. It
/// shares the connection of the mailbox with the syncs: after half a minute, whoever waits gets it, and
/// the change lines up again. So a change of many mails takes a while, but keeps nobody waiting for
/// long, and it can be stopped at any time.<br/><br/>
/// The log names a mailbox and counts mails, but never tells a subject, an address, or a folder.
/// </remarks>
public sealed partial class MailboxChangeService
{
    /// <summary>
    /// How long a change waits at most each time it lines up for the connection.
    /// </summary>
    /// <remarks>
    /// A sync gives the connection back after five minutes at the latest.
    /// </remarks>
    private static readonly TimeSpan WAIT_LIMIT = TimeSpan.FromMinutes(6);

    private readonly IMailboxAccess mailboxAccess;
    private readonly Func<CancellationToken, Task<IndexStoreClient>> getIndexStore;
    private readonly Func<CancellationToken, Task<ProvenanceStoreClient?>> getJournal;
    private readonly ILogger<MailboxChangeService> logger;

    /// <summary>
    /// The changes the AI makes right now, by their ids.
    /// </summary>
    private readonly ConcurrentDictionary<Guid, Guid> runningChangeIds = new();

    public MailboxChangeService(DataSourceEmbeddingService embeddingService, DatabaseClientProvider databaseClientProvider, ILogger<MailboxChangeService> logger)
        : this(embeddingService, databaseClientProvider.GetIndexStoreAsync, databaseClientProvider.TryGetProvenanceStoreAsync, logger)
    {
    }

    /// <summary>
    /// For tests, which put a scripted mail server in the place of a real one.
    /// </summary>
    internal MailboxChangeService(IMailboxAccess mailboxAccess, Func<CancellationToken, Task<IndexStoreClient>> getIndexStore, Func<CancellationToken, Task<ProvenanceStoreClient?>> getJournal, ILogger<MailboxChangeService> logger)
    {
        this.mailboxAccess = mailboxAccess;
        this.getIndexStore = getIndexStore;
        this.getJournal = getJournal;
        this.logger = logger;
    }

    /// <summary>
    /// Tells what a change would do, by the index alone.
    /// </summary>
    /// <remarks>
    /// The server may know better by now, so in the end, fewer mails may change, but never others.
    /// </remarks>
    /// <param name="mailbox">The mailbox.</param>
    /// <param name="request">What is supposed to change.</param>
    /// <param name="token">The cancellation token.</param>
    /// <returns>What would happen, or null when the index cannot be read right now.</returns>
    public async Task<MailboxChangePreview?> PreviewAsync(DataSourceMailbox mailbox, MailboxChangeRequest request, CancellationToken token)
    {
        var indexStore = await this.getIndexStore(token);
        if (!indexStore.IsAvailable)
            return null;

        var folders = ChangeableMailFolders.FromIndex(await indexStore.GetMailFoldersAsync(mailbox.Id, token), mailbox.RootFolder);
        if (request.Action.TargetFolderPath is { } targetFolderPath && !folders.TakesMails(targetFolderPath))
            return new([], new Dictionary<string, MailChangeResult>(StringComparer.Ordinal), 0, false);

        var mailIds = request.MailIds.Distinct(StringComparer.Ordinal).ToList();
        var places = await indexStore.GetMailPlacesAsync(mailbox.Id, mailIds, token);
        var plan = MailChangePlan.Create(mailIds, places, request.Action, folders, request.SourceFolderPaths, mailbox.MaxAge.GetReceivedSince(DateTimeOffset.UtcNow));
        var unchanged = plan.AlreadyDoneMailIds.Select(mailId => new KeyValuePair<string, MailChangeResult>(mailId, MailChangeResult.ALREADY_DONE)).Concat(plan.Settled).ToDictionary(StringComparer.Ordinal);
        return new(
            mailIds.Where(mailId => !unchanged.ContainsKey(mailId)).ToList(),
            unchanged,
            plan.Steps.SelectMany(step => step.Items).DistinctBy(item => item.MailId, StringComparer.Ordinal).Count(item => item.LeavesIndex),
            true);
    }

    /// <summary>
    /// Changes mails.
    /// </summary>
    /// <param name="request">What is supposed to change.</param>
    /// <param name="reportProgress">Learns how far the change has got. Called often, and from any thread.</param>
    /// <param name="stopToken">Stops the change after the current batch.</param>
    /// <returns>What came of it. Stopping a change ends it with a result as well, since some mails may have changed by then.</returns>
    public async Task<MailboxChangeOutcome> ChangeAsync(MailboxChangeRequest request, Action<MailboxChangeProgress>? reportProgress, CancellationToken stopToken)
    {
        ProvenanceStoreClient? journal;
        try
        {
            journal = await this.getJournal(stopToken);
        }
        catch (OperationCanceledException) when (stopToken.IsCancellationRequested)
        {
            return CreateUntouched(MailboxChangeStatus.STOPPED);
        }

        if (journal is null)
            return CreateUntouched(MailboxChangeStatus.NOT_UNDOABLE);

        var change = new MailboxChange(Guid.NewGuid(), request.OwnerId, request.MailboxId, request.Action, DateTimeOffset.UtcNow);
        this.runningChangeIds.TryAdd(change.Id, change.Id);
        try
        {
            return await this.CarryOutAsync(new RequestedMailboxChange(journal, change, request, reportProgress, this.logger), stopToken);
        }
        finally
        {
            this.runningChangeIds.TryRemove(change.Id, out _);
        }

        MailboxChangeOutcome CreateUntouched(MailboxChangeStatus reason) => new(reason, null, request.MailIds.Distinct(StringComparer.Ordinal).ToDictionary(mailId => mailId, _ => MailChangeResult.NOT_REACHED, StringComparer.Ordinal));
    }

    /// <summary>
    /// Carries out a change from its first lease to its last, and writes a line to the log about it.
    /// </summary>
    private async Task<MailboxChangeOutcome> CarryOutAsync(MailboxChangeRun run, CancellationToken stopToken)
    {
        var change = run.Change;
        var startedAt = Stopwatch.GetTimestamp();
        var status = await this.WorkThroughLeasesAsync(run, stopToken);
        var isSyncRequested = run.NeedsSync && await this.mailboxAccess.RequestMailboxSyncAsync(change.MailboxId);

        // Their indexes forgot the deleted mails, but learn only from a sync where a mail lies again, or what went on in folders this mailbox does not have:
        if (change.Action.IsDeletion && run.IsNoted)
            foreach (var mailboxId in run.OtherMailboxIds)
                await this.mailboxAccess.RequestMailboxSyncAsync(mailboxId);

        var outcome = new MailboxChangeOutcome(status, run.IsNoted ? change.Id : null, run.GetResults(), run.LeftIndexCount, run.ElsewhereCount, isSyncRequested);
        this.logger.LogInformation(
            "Change {ChangeId} in mailbox '{MailboxId}' ended with {Status} after {Seconds:F1} seconds. IsUndo={IsUndo}, IsMove={IsMove}, IsDeletion={IsDeletion}, Mails={MailCount}, Changed={ChangedCount}, AlreadyDone={AlreadyDoneCount}, NotReached={NotReachedCount}, Uncertain={UncertainCount}, LeftIndex={LeftIndexCount}, Elsewhere={ElsewhereCount}.",
            change.Id,
            change.MailboxId,
            status,
            Stopwatch.GetElapsedTime(startedAt).TotalSeconds,
            change.UndoesChangeId is not null,
            change.Action.MovesMails,
            change.Action.IsDeletion,
            outcome.Results.Count,
            outcome.Count(MailChangeResult.CHANGED),
            outcome.Count(MailChangeResult.ALREADY_DONE),
            outcome.Count(MailChangeResult.NOT_REACHED),
            outcome.Count(MailChangeResult.UNCERTAIN),
            outcome.LeftIndexCount,
            outcome.ElsewhereCount);

        return outcome;
    }

    /// <summary>
    /// Lines up for the connection until every mail had its turn, or something speaks against going on.
    /// </summary>
    /// <remarks>
    /// When the connection breaks, one more attempt finds out what became of the last batch, and goes on
    /// from there. A server which breaks the connection twice is left alone.
    /// </remarks>
    private async Task<MailboxChangeStatus> WorkThroughLeasesAsync(MailboxChangeRun run, CancellationToken stopToken)
    {
        var hasReconnected = false;
        while (true)
        {
            run.ReportWaiting();
            run.HadConnection = false;
            MailboxLeaseStatus leaseStatus;
            try
            {
                leaseStatus = (await this.mailboxAccess.ChangeMailboxAsync(run.Change.MailboxId, WAIT_LIMIT, run.WorkAsync, stopToken)).Status;
            }
            catch (OperationCanceledException) when (stopToken.IsCancellationRequested)
            {
                return MailboxChangeStatus.STOPPED;
            }

            if (run.Refusal is { } refusal)
                return refusal;

            if (run.IsComplete)
                return MailboxChangeStatus.DONE;

            if (stopToken.IsCancellationRequested)
                return MailboxChangeStatus.STOPPED;

            switch (leaseStatus)
            {
                case MailboxLeaseStatus.DONE:
                    continue;

                case MailboxLeaseStatus.CONNECTION_FAILED or MailboxLeaseStatus.TIMED_OUT when run.HadConnection && !hasReconnected:
                    hasReconnected = true;
                    continue;

                default:
                    return ToChangeStatus(leaseStatus);
            }
        }
    }

    private static MailboxChangeStatus ToChangeStatus(MailboxLeaseStatus status) => status switch
    {
        MailboxLeaseStatus.BUSY => MailboxChangeStatus.BUSY,
        MailboxLeaseStatus.SERVER_NOT_ALLOWED => MailboxChangeStatus.SERVER_NOT_ALLOWED,
        MailboxLeaseStatus.SIGN_IN_REFUSED => MailboxChangeStatus.SIGN_IN_REFUSED,
        MailboxLeaseStatus.PASSWORD_UNREADABLE => MailboxChangeStatus.PASSWORD_UNREADABLE,
        MailboxLeaseStatus.CONNECTION_FAILED or MailboxLeaseStatus.TIMED_OUT => MailboxChangeStatus.CONNECTION_FAILED,

        _ => MailboxChangeStatus.NOT_AVAILABLE,
    };
}