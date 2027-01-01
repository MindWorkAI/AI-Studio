using System.Collections.Concurrent;

using AIStudio.Tools.Databases.ProvenanceStore;

namespace AIStudio.Tools.Services.MailboxChanges;

/// <remarks>
/// The user undoes a change, never the AI. It goes on when the user leaves the chat meanwhile, so its state is kept here.
/// </remarks>
public sealed partial class MailboxChangeService
{
    /// <summary>
    /// How it stands with undoing changes, by the ids of the undone ones. What came of it stays until the app ends.
    /// </summary>
    private readonly ConcurrentDictionary<Guid, MailboxUndoState> undoStates = new();

    /// <summary>
    /// What stops undoing a change, by the id of the undone one. It is there as long as somebody undoes the change.
    /// </summary>
    private readonly ConcurrentDictionary<Guid, CancellationTokenSource> undoStopSources = new();

    /// <summary>
    /// Fires with the id of the undone change whenever undoing it starts, makes progress, or ends.
    /// </summary>
    /// <remarks>
    /// It fires on whatever thread the work runs. A component hands it over to its own context.
    /// </remarks>
    public event Action<Guid>? UndoStateChanged;

    /// <summary>
    /// Tells how it stands with undoing a change.
    /// </summary>
    /// <param name="changeId">The change.</param>
    /// <returns>The state, or null when nobody has tried to undo it since the app started.</returns>
    public MailboxUndoState? GetUndoState(Guid changeId) => this.undoStates.GetValueOrDefault(changeId);

    /// <summary>
    /// Lists the changes of a chat which the AI is done with, the oldest first. Those which undo another one are left out.
    /// </summary>
    /// <param name="ownerId">The chat.</param>
    /// <param name="token">The cancellation token.</param>
    public async Task<IReadOnlyList<MailboxChangeOverview>> GetChangesAsync(Guid ownerId, CancellationToken token)
    {
        if (await this.getJournal(token) is not { } journal)
            return [];

        var changes = await journal.GetMailboxChangesAsync(ownerId, token);
        return changes.Where(overview => overview.Change.UndoesChangeId is null && !this.runningChangeIds.ContainsKey(overview.Change.Id)).ToList();
    }

    /// <summary>
    /// Tells what undoing a change would do, by the journal and the index alone.
    /// </summary>
    /// <param name="change">The change.</param>
    /// <param name="token">The cancellation token.</param>
    /// <returns>What would happen, or null when nobody can tell right now.</returns>
    public async Task<MailboxUndoPreview?> PreviewUndoAsync(MailboxChange change, CancellationToken token)
    {
        var indexStore = await this.getIndexStore(token);
        if (await this.getJournal(token) is not { } journal || !indexStore.IsAvailable)
            return null;

        var changedMailIds = (await GetMailIdsAsync(journal, change.Id, MailChangeState.CHANGED, token)).ToHashSet(StringComparer.Ordinal);
        var pendingMailIds = await GetMailIdsAsync(journal, change.Id, MailChangeState.PENDING, token);
        var mailIds = changedMailIds.Union(pendingMailIds, StringComparer.Ordinal).ToList();
        var knownMailIds = await indexStore.GetKnownMailIdsAsync(change.MailboxId, mailIds, token);

        // The index knows nothing of the folder for deleted mails, so nobody can tell beforehand which of them are still there:
        var movedOnCount = change.Action is { IsDeletion: false, TargetFolderPath: { } targetFolderPath }
            ? (await indexStore.GetMailPlacesAsync(change.MailboxId, changedMailIds, token)).Count(mail => mail.Locations.All(location => location.FolderPath != targetFolderPath))
            : 0;

        return new(mailIds.Count, movedOnCount, mailIds.Count - knownMailIds.Count);
    }

    /// <summary>
    /// Changes the mails of a change back, as far as they are still as AI Studio left them.
    /// </summary>
    /// <param name="change">The change to undo.</param>
    /// <returns>What came of it, or null when somebody undoes the change already, or it is still on its way.</returns>
    public async Task<MailboxChangeOutcome?> UndoAsync(MailboxChange change)
    {
        using var stopSource = new CancellationTokenSource();
        if (this.runningChangeIds.ContainsKey(change.Id) || !this.undoStopSources.TryAdd(change.Id, stopSource))
            return null;

        this.SetUndoState(change.Id, new(new(0, 0, true), null));
        MailboxChangeOutcome? outcome = null;
        try
        {
            outcome = await this.UndoAsync(change, stopSource.Token);
        }
        catch (OperationCanceledException) when (stopSource.IsCancellationRequested)
        {
            outcome = new(MailboxChangeStatus.STOPPED, null, new Dictionary<string, MailChangeResult>());
        }
        catch (Exception exception)
        {
            this.logger.LogError(exception, "Undoing change {ChangeId} in mailbox '{MailboxId}' failed.", change.Id, change.MailboxId);
        }
        finally
        {
            outcome ??= new(MailboxChangeStatus.NOT_AVAILABLE, null, new Dictionary<string, MailChangeResult>());
            this.undoStopSources.TryRemove(change.Id, out _);
            this.SetUndoState(change.Id, new(this.undoStates[change.Id].Progress, outcome));
        }

        return outcome;
    }

    /// <summary>
    /// Stops undoing a change after the current batch. The mails which are back by then stay so.
    /// </summary>
    /// <param name="changeId">The change which is being undone.</param>
    public void StopUndo(Guid changeId)
    {
        try
        {
            if (this.undoStopSources.TryGetValue(changeId, out var stopSource))
                stopSource.Cancel();
        }
        catch (ObjectDisposedException)
        {
            // It came to its end at this very moment.
        }
    }

    private async Task<MailboxChangeOutcome> UndoAsync(MailboxChange change, CancellationToken stopToken)
    {
        if (await this.getJournal(stopToken) is not { } journal)
            return new(MailboxChangeStatus.NOT_UNDOABLE, null, new Dictionary<string, MailChangeResult>());

        var earlierUndoIds = (await journal.GetMailboxChangesAsync(change.OwnerId, stopToken))
            .Where(overview => overview.Change.UndoesChangeId == change.Id)
            .Select(overview => overview.Change.Id)
            .ToList();

        var mailIds = (await GetMailIdsAsync(journal, change.Id, MailChangeState.CHANGED, stopToken)).Concat(await GetMailIdsAsync(journal, change.Id, MailChangeState.PENDING, stopToken)).ToList();
        var undo = new MailboxChange(Guid.NewGuid(), change.OwnerId, change.MailboxId, change.Action, DateTimeOffset.UtcNow, change.Id);
        return await this.CarryOutAsync(new MailboxUndo(journal, undo, change.Id, earlierUndoIds, mailIds, progress => this.SetUndoState(change.Id, new(progress, null)), this.logger), stopToken);
    }

    private void SetUndoState(Guid changeId, MailboxUndoState state)
    {
        this.undoStates[changeId] = state;
        this.UndoStateChanged?.Invoke(changeId);
    }

    private static async Task<IEnumerable<string>> GetMailIdsAsync(ProvenanceStoreClient journal, Guid changeId, MailChangeState state, CancellationToken token) =>
        (await journal.GetMailChangeBatchesAsync(changeId, state, token)).SelectMany(batch => batch.Mails).Select(mail => mail.MailId);
}