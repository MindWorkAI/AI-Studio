using System.Diagnostics;

using AIStudio.Tools.Databases;
using AIStudio.Tools.Databases.ProvenanceStore;
using AIStudio.Tools.Services.Indexing;

namespace AIStudio.Tools.Services.MailboxChanges;

/// <summary>
/// Creates and renames folders in mailboxes on behalf of a chat.
/// </summary>
/// <remarks>
/// Nobody can undo this in AI Studio, unlike the changes of MailboxChangeService, and there is no way to delete a folder:
/// its mails would go along with it. The log names a mailbox, but never a folder.
/// </remarks>
public sealed class MailboxFolderService
{
    private readonly IMailboxAccess mailboxAccess;
    private readonly Func<CancellationToken, Task<ProvenanceStoreClient?>> getJournal;
    private readonly ILogger<MailboxFolderService> logger;

    public MailboxFolderService(DataSourceEmbeddingService embeddingService, DatabaseClientProvider databaseClientProvider, ILogger<MailboxFolderService> logger)
        : this(embeddingService, databaseClientProvider.TryGetProvenanceStoreAsync, logger)
    {
    }

    /// <summary>
    /// For tests, which put a scripted mail server in the place of a real one.
    /// </summary>
    internal MailboxFolderService(IMailboxAccess mailboxAccess, Func<CancellationToken, Task<ProvenanceStoreClient?>> getJournal, ILogger<MailboxFolderService> logger)
    {
        this.mailboxAccess = mailboxAccess;
        this.getJournal = getJournal;
        this.logger = logger;
    }

    /// <summary>
    /// Creates a folder.
    /// </summary>
    /// <param name="mailboxId">The id of the mailbox.</param>
    /// <param name="parentFolderPath">The full path of the folder to create it in, or null for the root folder of the mailbox.</param>
    /// <param name="name">The name of the new folder.</param>
    /// <param name="stopToken">Stops the change as long as nothing was sent to the server.</param>
    /// <returns>What came of it.</returns>
    public Task<MailFolderOutcome> CreateAsync(string mailboxId, string? parentFolderPath, string name, CancellationToken stopToken)
    {
        var creation = new MailFolderCreation(parentFolderPath, name);
        return this.CarryOutAsync(mailboxId, creation, () => this.mailboxAccess.ChangeMailboxAsync(mailboxId, MailboxChangeService.WAIT_LIMIT, lease => creation.WorkAsync(lease, stopToken), stopToken), stopToken);
    }

    /// <summary>
    /// Gives a folder another name. It stays where it is, with its mails and the folders inside it.
    /// </summary>
    /// <param name="mailboxId">The id of the mailbox.</param>
    /// <param name="folderPath">The full path of the folder.</param>
    /// <param name="newName">The new name, without the path.</param>
    /// <param name="stopToken">Stops the change as long as nothing was sent to the server.</param>
    /// <returns>What came of it.</returns>
    public async Task<MailFolderOutcome> RenameAsync(string mailboxId, string folderPath, string newName, CancellationToken stopToken)
    {
        ProvenanceStoreClient? journal;
        try
        {
            journal = await this.getJournal(stopToken);
        }
        catch (OperationCanceledException) when (stopToken.IsCancellationRequested)
        {
            return new(MailboxChangeStatus.STOPPED);
        }

        // It names the folder, and has to follow, or the user could no longer undo what the AI did there before:
        if (journal is null)
            return new(MailboxChangeStatus.NOT_UNDOABLE);

        var renaming = new MailFolderRenaming(journal, folderPath, newName, this.logger);
        return await this.CarryOutAsync(mailboxId, renaming, () => this.mailboxAccess.ChangeAccountAsync(mailboxId, MailboxChangeService.WAIT_LIMIT, lease => renaming.WorkAsync(lease, stopToken), stopToken), stopToken);
    }

    /// <summary>
    /// Carries out a change, asks for the syncs it needs, and writes a line to the log about it.
    /// </summary>
    private async Task<MailFolderOutcome> CarryOutAsync(string mailboxId, MailFolderChange change, Func<Task<MailboxLeaseResult<bool>>> workAsync, CancellationToken stopToken)
    {
        var startedAt = Stopwatch.GetTimestamp();
        var outcome = await this.WorkThroughLeasesAsync(mailboxId, change, workAsync, stopToken);

        // Without an outcome, nobody had a look at the folders after the command:
        var mailboxIdsToSync = outcome.Status is MailboxChangeStatus.FOLDER_UNCERTAIN && change.MailboxIdsToSync.Count is 0 ? [mailboxId] : change.MailboxIdsToSync;
        foreach (var mailboxIdToSync in mailboxIdsToSync)
        {
            var isSyncRequested = await this.mailboxAccess.RequestMailboxSyncAsync(mailboxIdToSync);
            if (mailboxIdToSync == mailboxId)
                outcome = outcome with { IsSyncRequested = isSyncRequested };
        }

        this.logger.LogInformation(
            "Changing a folder of mailbox '{MailboxId}' ended with {Status} after {Seconds:F1} seconds. IsRenaming={IsRenaming}, WasSent={WasSent}, IsIndexBehind={IsIndexBehind}, LostEarlierChanges={LostEarlierChanges}, MailboxesToSync={MailboxesToSync}.",
            mailboxId,
            outcome.Status,
            Stopwatch.GetElapsedTime(startedAt).TotalSeconds,
            change is MailFolderRenaming,
            change.WasSent,
            outcome.IsIndexBehind,
            outcome.LostEarlierChanges,
            mailboxIdsToSync.Count);

        return outcome;
    }

    /// <summary>
    /// Lines up for the connection, and once more when it breaks, to find out what the server did.
    /// </summary>
    private async Task<MailFolderOutcome> WorkThroughLeasesAsync(string mailboxId, MailFolderChange change, Func<Task<MailboxLeaseResult<bool>>> workAsync, CancellationToken stopToken)
    {
        var hasReconnected = false;
        while (true)
        {
            change.HadConnection = false;
            MailboxLeaseStatus leaseStatus;
            try
            {
                leaseStatus = (await workAsync()).Status;
            }
            catch (OperationCanceledException) when (stopToken.IsCancellationRequested)
            {
                return change.Outcome ?? CreateUnfinished(MailboxChangeStatus.STOPPED);
            }
            catch (Exception exception) when (change.Outcome is not null)
            {
                // The server did its part, so only the index is behind now:
                this.logger.LogError(exception, "A folder of mailbox '{MailboxId}' changed, but something failed afterward.", mailboxId);
                return change.Outcome;
            }

            if (change.Outcome is { } outcome)
                return outcome;

            if (leaseStatus is not (MailboxLeaseStatus.CONNECTION_FAILED or MailboxLeaseStatus.TIMED_OUT) || !change.HadConnection || hasReconnected)
                return CreateUnfinished(leaseStatus.ToChangeStatus());

            hasReconnected = true;
        }

        MailFolderOutcome CreateUnfinished(MailboxChangeStatus status) => change.WasSent ? new(MailboxChangeStatus.FOLDER_UNCERTAIN, IsIndexBehind: true) : new(status);
    }
}