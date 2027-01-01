using AIStudio.Tools.Databases.IndexStore;
using AIStudio.Tools.Databases.ProvenanceStore;
using AIStudio.Tools.Mail;
using AIStudio.Tools.Services.Indexing;

namespace AIStudio.Tools.Services.MailboxChanges;

/// <summary>
/// A change in a mailbox on its way through as many leases as it takes.
/// </summary>
/// <remarks>
/// The mails go in batches, and each one takes the same path: look at the mails on the server, note what
/// is about to happen, send the command, look again, note what became of the mails, and let the index
/// follow. So a crash or a broken connection leaves the mails of one batch in the dark at most, and the
/// note tells where to look for them.<br/><br/>
/// Once a command was sent, nothing but the lease itself ends the work on its batch: the databases get no
/// token from then on. A command is never repeated without having looked what became of the first one.
/// </remarks>
/// <param name="journal">Where to note the change.</param>
/// <param name="change">The change.</param>
/// <param name="tally">Keeps count of what became of the mails.</param>
/// <param name="logger">The log. It never learns the name of a folder.</param>
internal abstract class MailboxChangeRun(ProvenanceStoreClient journal, MailboxChange change, MailChangeTally tally, ILogger logger)
{
    /// <summary>
    /// How many mails change at once.
    /// </summary>
    /// <remarks>
    /// Fewer than it takes for a sync to ask the user whether so many mails may go, cf. IndexRemovalGuard.
    /// Whatever goes wrong between the server and the index, a single batch never brings up that question.
    /// </remarks>
    internal const int MAX_MAILS_PER_BATCH = 90;

    /// <summary>
    /// For how many mails at once the index tells where they lie.
    /// </summary>
    /// <remarks>
    /// About as many as change before the connection goes back. Whatever happens to the other mails until then is thus known when it is their turn.
    /// </remarks>
    protected const int MAX_MAILS_PER_PLAN = 20 * MAX_MAILS_PER_BATCH;

    /// <summary>
    /// For how many mails at once the server tells what is needed to recognize them.
    /// </summary>
    private const int MAX_SUMMARIES_PER_REQUEST = 100;

    private readonly HashSet<string> leftMailIds = new(StringComparer.Ordinal);
    private readonly HashSet<string> elsewhereMailIds = new(StringComparer.Ordinal);

    /// <summary>
    /// The deleted mails which may still lie in another folder. Nobody has looked yet, or not every folder had its turn.
    /// </summary>
    private readonly HashSet<string> uncheckedMailIds = new(StringComparer.Ordinal);

    private UnsettledMailChange? unsettledChange;

    /// <summary>
    /// The change. When it deletes mails, it learns on the way which folder they go into, and before it is noted.
    /// </summary>
    public MailboxChange Change { get; protected set; } = change;

    /// <summary>
    /// The other mailboxes of the same account.
    /// </summary>
    public IReadOnlyList<string> OtherMailboxIds { get; private set; } = [];

    /// <summary>
    /// Whether it was the turn of every mail.
    /// </summary>
    public bool IsComplete { get; private set; }

    /// <summary>
    /// Why the change ends although mails are left, or null while nothing speaks against going on.
    /// </summary>
    public MailboxChangeStatus? Refusal { get; protected set; }

    /// <summary>
    /// Whether the change was noted, which happens right before the first command.
    /// </summary>
    public bool IsNoted { get; private set; }

    /// <summary>
    /// Whether the server turned out not to stand as the index says.
    /// </summary>
    public bool NeedsSync { get => field || this.uncheckedMailIds.Count > 0; private set; }

    /// <summary>
    /// Whether the change had the connection since this was reset. Otherwise, a failure means that no connection came about.
    /// </summary>
    public bool HadConnection { get; set; }

    /// <summary>
    /// How many of the changed mails the index no longer holds.
    /// </summary>
    public int LeftIndexCount => this.leftMailIds.Count;

    /// <summary>
    /// How many of the moved or deleted mails lie in another folder as well.
    /// </summary>
    public int ElsewhereCount => this.elsewhereMailIds.Count;

    protected MailChangeTally Tally => tally;

    /// <summary>
    /// Tells what became of the mails so far.
    /// </summary>
    public IReadOnlyDictionary<string, MailChangeResult> GetResults() => tally.GetResults((this.unsettledChange?.Items ?? []).Select(item => item.MailId));

    /// <summary>
    /// Tells that the change waits for its turn.
    /// </summary>
    public void ReportWaiting() => tally.Report(true);

    /// <summary>
    /// Changes mails until the lease should end, or nothing is left to do.
    /// </summary>
    /// <param name="lease">The connection.</param>
    public async Task<bool> WorkAsync(MailboxChangeLease lease)
    {
        this.HadConnection = true;
        // The wait is over, but the first batch may take its time:
        tally.Report(isWaiting: false);
        var workplace = await MailChangeWorkplace.EnterAsync(lease);
        this.OtherMailboxIds = lease.Account.OtherMailboxIds;
        if (this.Change.Action is { IsDeletion: true, TargetFolderPath: { } deletionFolderPath })
            await workplace.UseDeletionFolderAsync(deletionFolderPath);

        if (this.unsettledChange is { } unsettled)
        {
            await this.SettleLaterAsync(unsettled, workplace, true);
            this.unsettledChange = null;
        }

        await this.ChangeUntilEndAsync(workplace);
        await this.LookForDeletedMailsAsync(workplace);
        await UpdateFolderCountsAsync(workplace);
        return true;
    }

    /// <summary>
    /// Works out what to do next, with the folders and the index as they are now.
    /// </summary>
    /// <param name="workplace">The connection and all that belongs to it.</param>
    /// <returns>The next steps, or none when nothing is left.</returns>
    protected abstract Task<IReadOnlyList<MailChangeStep>> PlanNextAsync(MailChangeWorkplace workplace);

    /// <summary>
    /// Takes note of what became of a mail in one folder.
    /// </summary>
    /// <param name="step">What the mail was supposed to change by.</param>
    /// <param name="item">The mail.</param>
    /// <param name="result">What became of it.</param>
    protected abstract void Record(MailChangeStep step, MailChangeItem item, MailChangeResult result);

    /// <summary>
    /// Looks what became of a batch which was sent over another connection, maybe before a crash.
    /// </summary>
    /// <param name="unsettled">The batch.</param>
    /// <param name="workplace">The connection and all that belongs to it.</param>
    /// <param name="finishesMove">Whether to take mails out of their old folder which were only copied so far. Otherwise, they stay there.</param>
    protected async Task SettleLaterAsync(UnsettledMailChange unsettled, MailChangeWorkplace workplace, bool finishesMove)
    {
        var batch = unsettled.Batch;
        if (workplace.FindFolder(batch.FolderPath) is null || (await workplace.OpenForChangesAsync(batch.FolderPath)).State.UidValidity != batch.UidValidity)
        {
            // The UIDs mean nothing any more, so nobody can tell what became of these mails:
            this.NeedsSync = true;
            await journal.SettleMailChangeBatchAsync(batch.Id, unsettled.Items.ToDictionary(item => item.Uid, _ => new MailChangeOutcome(MailChangeState.NOT_FOUND)), CancellationToken.None);
            this.RecordAll(new(batch.FolderPath, batch.UidValidity, batch.Action, [], batch.UndoesBatchId), unsettled.Items, MailChangeResult.UNCERTAIN);
            return;
        }

        await this.SettleAsync(unsettled, workplace, new Dictionary<long, long>(), false, finishesMove);
    }

    private async Task ChangeUntilEndAsync(MailChangeWorkplace workplace)
    {
        while (this.Refusal is null && !workplace.MustEnd)
        {
            var steps = await this.PlanNextAsync(workplace);
            if (this.Refusal is not null)
                return;

            if (steps.Count is 0)
            {
                this.IsComplete = true;
                return;
            }

            foreach (var step in steps)
            {
                if (this.Refusal is not null || workplace.MustEnd)
                    return;

                await this.CarryOutAsync(step, workplace);
            }
        }
    }

    private async Task CarryOutAsync(MailChangeStep step, MailChangeWorkplace workplace)
    {
        var targetFolder = step.Action.TargetFolderPath is { } targetFolderPath ? workplace.FindFolder(targetFolderPath) : null;
        if (workplace.FindFolder(step.FolderPath) is null || (step.Action.TargetFolderPath is not null && targetFolder is null))
        {
            this.RecordAll(step, step.Items, MailChangeResult.FOLDER_MISSING);
            return;
        }

        MailFolderState? targetState = null;
        if (targetFolder is not null)
        {
            //
            // The UID which the server gives the next mail is where to look for the moved ones, should the
            // connection break. Without it, a mail could get lost from sight:
            //
            if (workplace.Connector.MovesMailsSafely)
                targetState = await workplace.GetStateAsync(targetFolder.Path);

            if (targetState?.UidNext is null)
            {
                this.Refusal = MailboxChangeStatus.MOVING_NOT_SUPPORTED;
                return;
            }

            if (targetState.UidValidity != targetFolder.UidValidity)
            {
                this.NeedsSync = true;
                this.RecordAll(step, step.Items, MailChangeResult.INDEX_OUTDATED);
                return;
            }
        }

        var sentCount = 0;
        foreach (var items in step.Items.Chunk(MAX_MAILS_PER_BATCH))
        {
            if (this.Refusal is not null || workplace.MustEnd)
                return;

            var folder = await workplace.OpenForChangesAsync(step.FolderPath);
            if (folder.State.UidValidity != step.UidValidity)
            {
                this.NeedsSync = true;
                this.RecordAll(step, step.Items.Skip(sentCount), MailChangeResult.INDEX_OUTDATED);
                return;
            }

            if (!CanCarryOut(step.Action, folder))
            {
                this.RecordAll(step, step.Items.Skip(sentCount), MailChangeResult.FOLDER_READ_ONLY);
                return;
            }

            await this.ChangeBatchAsync(step, items, workplace, targetState);
            workplace.HasSentBatch = true;
            sentCount += items.Length;
        }
    }

    private async Task ChangeBatchAsync(MailChangeStep step, IReadOnlyList<MailChangeItem> items, MailChangeWorkplace workplace, MailFolderState? targetState)
    {
        var token = workplace.Lease.CommandToken;
        var flagsBefore = await workplace.Connector.FetchFlagsAsync(items.Select(item => item.Uid).ToList(), null, token);
        var missingItems = items.Where(item => !flagsBefore.ContainsKey(item.Uid)).ToList();
        if (missingItems.Count > 0)
        {
            //
            // At Gmail, a mail vanishes from all folders once it goes into the trash. So it is no surprise
            // when a mail which was deleted from another folder just now is gone from this one, too:
            //
            if (missingItems.Any(item => !this.uncheckedMailIds.Contains(item.MailId)))
                this.NeedsSync = true;

            if (step.Action.IsDeletion)
                await workplace.ForgetPlacesAsync(step.FolderPath, step.UidValidity, missingItems.Select(item => item.Uid).ToList());

            this.RecordAll(step, missingItems, MailChangeResult.NOT_FOUND);
        }

        var fulfilledItems = items.Where(item => flagsBefore.TryGetValue(item.Uid, out var flags) && MailChangePlan.IsFulfilled(flags, step.Action)).ToList();
        if (fulfilledItems.Count > 0)
        {
            // The index may not have heard of it yet:
            await workplace.Index.UpdateMailFlagsAsync(workplace.MailboxId, step.FolderPath, fulfilledItems.ToDictionary(item => item.Uid, item => flagsBefore[item.Uid]), CancellationToken.None);
            this.RecordAll(step, fulfilledItems, MailChangeResult.ALREADY_DONE);
        }

        var itemsToChange = items.Except(missingItems).Except(fulfilledItems).ToList();
        if (itemsToChange.Count is 0)
            return;

        var entries = itemsToChange.Select(item => new MailChangeEntry(item.MailId, item.Uid, flagsBefore[item.Uid].IsSeen, flagsBefore[item.Uid].IsFlagged, UndoesUid: item.UndoesUid)).ToList();
        var batch = new MailChangeBatch(Guid.NewGuid(), step.FolderPath, step.UidValidity, step.Action, targetState?.UidValidity, targetState?.UidNext, step.UndoesBatchId, entries);
        if (!await this.NoteAsync(batch))
            return;

        var unsettled = new UnsettledMailChange(batch, itemsToChange, flagsBefore);
        this.unsettledChange = unsettled;
        IReadOnlyDictionary<long, long> newUids = new Dictionary<long, long>();
        var isConfirmed = true;
        try
        {
            var uids = itemsToChange.Select(item => item.Uid).ToList();
            if (step.Action.TargetFolderPath is { } targetFolderPath)
                newUids = (await workplace.Connector.MoveMailsAsync(uids, targetFolderPath, token)).NewUids;
            else
                await workplace.Connector.SetFlagsAsync(uids, step.Action.SetSeen, step.Action.SetFlagged, token);
        }
        catch (MailboxConnectionException exception) when (exception.Failure is MailboxConnectionFailure.SERVER_ERROR)
        {
            //
            // The connection still works, but the server said no, e.g., since the mailbox is full. The next
            // batch would hear the same:
            //
            logger.LogWarning("The server of mailbox '{MailboxId}' refused to change {MailCount} mails, so the change ends.", workplace.MailboxId, itemsToChange.Count);
            this.Refusal = MailboxChangeStatus.SERVER_REFUSED;
            isConfirmed = false;
        }

        await this.SettleAsync(unsettled, workplace, newUids, isConfirmed, true);
        this.unsettledChange = null;
        tally.Report(false);
    }

    /// <summary>
    /// Notes a batch before it is sent to the server, and the change itself before its first batch.
    /// </summary>
    /// <returns>False when nothing can be noted. Then the change ends, since nobody could undo what comes next.</returns>
    private async Task<bool> NoteAsync(MailChangeBatch batch)
    {
        try
        {
            this.IsNoted = this.IsNoted || await journal.BeginMailboxChangeAsync(this.Change, CancellationToken.None);
            if (this.IsNoted)
            {
                await journal.BeginMailChangeBatchAsync(this.Change.Id, batch, CancellationToken.None);
                return true;
            }
        }
        catch (Exception exception)
        {
            logger.LogError(exception, "A change in mailbox '{MailboxId}' could not be noted, so it ends.", this.Change.MailboxId);
        }

        this.Refusal = MailboxChangeStatus.NOT_UNDOABLE;
        return false;
    }

    /// <summary>
    /// Looks what became of a batch, notes it, and lets the index follow. Its folder is open.
    /// </summary>
    /// <param name="unsettled">The batch.</param>
    /// <param name="workplace">The connection and all that belongs to it.</param>
    /// <param name="newUids">The new UIDs of moved mails, as far as the server told them.</param>
    /// <param name="isConfirmed">Whether the server confirmed the command. Otherwise, it may never have arrived.</param>
    /// <param name="finishesMove">Whether to take mails out of their old folder which were only copied so far.</param>
    private async Task SettleAsync(UnsettledMailChange unsettled, MailChangeWorkplace workplace, IReadOnlyDictionary<long, long> newUids, bool isConfirmed, bool finishesMove)
    {
        var batch = unsettled.Batch;
        var uids = unsettled.Items.Select(item => item.Uid).ToList();
        var flagsAfter = await workplace.Connector.FetchFlagsAsync(uids, null, workplace.Lease.CommandToken);
        var outcomes = new Dictionary<long, MailChangeOutcome>();
        var copiedOnlyUids = new HashSet<long>();
        if (batch.Action.TargetFolderPath is null)
        {
            // A mail which is gone just after the server confirmed the command changed before it went:
            foreach (var uid in uids)
                outcomes[uid] = new(flagsAfter.TryGetValue(uid, out var flags)
                    ? MailChangePlan.IsFulfilled(flags, batch.Action) ? MailChangeState.CHANGED : MailChangeState.NOT_CHANGED
                    : isConfirmed ? MailChangeState.CHANGED : MailChangeState.NOT_FOUND);
        }
        else
        {
            var foundUids = uids.All(newUids.ContainsKey) ? newUids : await FindMovedMailsAsync(unsettled, newUids, workplace);
            if (!workplace.Connector.MovesMailsInOneStep && foundUids.Keys.Any(flagsAfter.ContainsKey))
            {
                flagsAfter = await FinishMoveAsync(batch, foundUids.Keys.Where(flagsAfter.ContainsKey).ToList(), flagsAfter, workplace, finishesMove);
                copiedOnlyUids.UnionWith(foundUids.Keys.Where(flagsAfter.ContainsKey));
            }

            foreach (var uid in uids)
                outcomes[uid] = foundUids.TryGetValue(uid, out var newUid) && !copiedOnlyUids.Contains(uid)
                    ? new(MailChangeState.CHANGED, newUid)
                    : new(flagsAfter.ContainsKey(uid) ? MailChangeState.NOT_CHANGED : MailChangeState.NOT_FOUND);
        }

        await journal.SettleMailChangeBatchAsync(batch.Id, outcomes, CancellationToken.None);
        await this.FollowInIndexAsync(unsettled, outcomes, flagsAfter, workplace);

        workplace.ChangedFolderPaths.Add(batch.FolderPath);
        if (batch.Action.TargetFolderPath is { } targetFolderPath)
            workplace.ChangedFolderPaths.Add(targetFolderPath);

        var step = new MailChangeStep(batch.FolderPath, batch.UidValidity, batch.Action, unsettled.Items, batch.UndoesBatchId);
        foreach (var item in unsettled.Items)
        {
            var state = outcomes[item.Uid].State;
            if (state is MailChangeState.CHANGED && item.LeavesIndex)
                this.leftMailIds.Add(item.MailId);

            if (state is MailChangeState.CHANGED && item.LiesElsewhere)
                this.elsewhereMailIds.Add(item.MailId);

            // A batch of an undone change, which is settled only now, deletes nothing anew, cf. MailboxUndo:
            if (state is MailChangeState.CHANGED && batch.Action.IsDeletion)
                this.uncheckedMailIds.Add(item.MailId);

            if (copiedOnlyUids.Contains(item.Uid))
                this.Record(step, item, MailChangeResult.COPIED_ONLY);
            else if (state is not MailChangeState.NOT_CHANGED)
                this.Record(step, item, state is MailChangeState.CHANGED ? MailChangeResult.CHANGED : MailChangeResult.NOT_FOUND);
            else if (isConfirmed || this.Refusal is not null)
                this.Record(step, item, MailChangeResult.REFUSED);

            // Otherwise, the command never arrived. The mail is as it was, so it takes its turn again.
        }

        if (copiedOnlyUids.Count > 0 || outcomes.Values.Any(outcome => outcome.State is MailChangeState.NOT_FOUND))
            this.NeedsSync = true;
    }

    /// <summary>
    /// Looks for moved mails in the folder they went into, when the server did not tell their new UIDs.
    /// </summary>
    /// <remarks>
    /// Every mail which arrived there since gets its id as during a sync, cf. MailContentKey. The other folder is open afterward.
    /// </remarks>
    /// <returns>All new UIDs which are known by now, by the old ones.</returns>
    private static async Task<IReadOnlyDictionary<long, long>> FindMovedMailsAsync(UnsettledMailChange unsettled, IReadOnlyDictionary<long, long> knownUids, MailChangeWorkplace workplace)
    {
        var batch = unsettled.Batch;
        var newUids = knownUids.ToDictionary();
        if (batch.Action.TargetFolderPath is not { } targetFolderPath || workplace.FindFolder(targetFolderPath) is null)
            return newUids;

        var state = await workplace.OpenForReadingAsync(targetFolderPath);
        if (state.UidValidity != batch.TargetUidValidity)
            return newUids;

        // The same mail may have moved twice, when it lay twice in the old folder:
        var missingUids = unsettled.Items
            .Where(item => !newUids.ContainsKey(item.Uid))
            .GroupBy(item => item.MailId, StringComparer.Ordinal)
            .ToDictionary(mail => mail.Key, mail => new Queue<long>(mail.Select(item => item.Uid)), StringComparer.Ordinal);

        var token = workplace.Lease.CommandToken;
        var arrivedUids = (await workplace.Connector.SearchIndexedMailsAsync(null, token)).Where(uid => uid >= batch.TargetUidNext).Except(knownUids.Values);
        foreach (var uids in arrivedUids.Chunk(MAX_SUMMARIES_PER_REQUEST))
        {
            foreach (var summary in await workplace.Connector.FetchSummariesAsync(uids, token))
            {
                var mailId = IndexedDocumentIds.CreateParentId(workplace.MailboxId, MailContentKey.Create(MailSummaryReader.ReadIdentity(summary)));
                if (missingUids.TryGetValue(mailId, out var oldUids) && oldUids.TryDequeue(out var oldUid))
                    newUids[oldUid] = summary.UniqueId.Id;
            }

            if (missingUids.Values.All(oldUids => oldUids.Count is 0))
                break;
        }

        return newUids;
    }

    /// <summary>
    /// Deals with mails which lie in both folders, since a server without MOVE got only as far as copying them.
    /// </summary>
    /// <returns>The flags of those mails of the batch which still lie in the old folder.</returns>
    private static async Task<IReadOnlyDictionary<long, MailFlags>> FinishMoveAsync(MailChangeBatch batch, IReadOnlyList<long> copiedUids, IReadOnlyDictionary<long, MailFlags> flagsAfter, MailChangeWorkplace workplace, bool finishesMove)
    {
        var folder = await workplace.OpenForChangesAsync(batch.FolderPath);
        if (folder.State.UidValidity != batch.UidValidity)
            return flagsAfter;

        var token = workplace.Lease.CommandToken;
        try
        {
            if (finishesMove)
                await workplace.Connector.RemoveCopiedMailsAsync(copiedUids, token);
        }
        catch (MailboxConnectionException exception) when (exception.Failure is MailboxConnectionFailure.SERVER_ERROR)
        {
            // The mails stay in both folders then, which the result tells the user.
        }

        flagsAfter = await workplace.Connector.FetchFlagsAsync(batch.Mails.Select(mail => mail.Uid).ToList(), null, token);
        try
        {
            // Or another mail program would remove them one day:
            await workplace.Connector.KeepMailsAsync(copiedUids.Where(flagsAfter.ContainsKey).ToList(), token);
        }
        catch (MailboxConnectionException exception) when (exception.Failure is MailboxConnectionFailure.SERVER_ERROR)
        {
            // The mark was probably never set, since the server refuses to change the folder.
        }

        return flagsAfter;
    }

    /// <summary>
    /// Lets the index follow what became of a batch.
    /// </summary>
    private async Task FollowInIndexAsync(UnsettledMailChange unsettled, IReadOnlyDictionary<long, MailChangeOutcome> outcomes, IReadOnlyDictionary<long, MailFlags> flagsAfter, MailChangeWorkplace workplace)
    {
        var batch = unsettled.Batch;
        var targetFolder = batch.Action.TargetFolderPath is { } targetFolderPath ? workplace.Folders.Find(targetFolderPath) : null;

        // No index knows the folder for deleted mails. As far as it is concerned, mails in there lie nowhere:
        var goesOutOfSight = targetFolder is null && batch.Action.MovesMails;
        var folder = targetFolder ?? workplace.Folders.Find(batch.FolderPath);
        if (folder is null)
            return;

        var gonePlaces = new List<long>();
        var newUids = new Dictionary<long, long>();

        // What the server told just now may be news to the index, and the flags of a moved mail go along with it:
        var knownFlags = unsettled.FlagsBefore.ToDictionary();
        foreach (var (uid, flags) in flagsAfter)
            knownFlags[uid] = flags;

        foreach (var item in unsettled.Items)
        {
            var outcome = outcomes[item.Uid];
            var flags = knownFlags.GetValueOrDefault(item.Uid);
            var staysInFolder = flagsAfter.ContainsKey(item.Uid);
            if (goesOutOfSight || outcome.State is not MailChangeState.CHANGED)
            {
                if (!staysInFolder)
                    gonePlaces.Add(item.Uid);

                continue;
            }

            // Only a change which takes a reason away to keep the mail lets the index forget it:
            var belongsIntoIndex = (targetFolder is null && batch.Action.SetFlagged is not false) || MailChangePlan.BelongsIntoIndex(folder, item.ReceivedAtUtc, flags.IsFlagged, workplace.ReceivedSince);
            if (outcome.NewUid is { } newUid)
            {
                // At Gmail, a mail stays in the folder which holds all mails:
                if (belongsIntoIndex && item.IsIndexed && !staysInFolder)
                    newUids[item.Uid] = newUid;
                else if (belongsIntoIndex)
                    await this.LinkInIndexAsync(item.MailId, new(folder.Path, newUid, flags), workplace);
                else if (!staysInFolder)
                    gonePlaces.Add(item.Uid);
            }
            else if (!staysInFolder || !belongsIntoIndex)
                gonePlaces.Add(item.Uid);
            else if (!item.IsIndexed)
                await this.LinkInIndexAsync(item.MailId, new(folder.Path, item.Uid, flags), workplace);
        }

        await workplace.Index.UpdateMailFlagsAsync(workplace.MailboxId, batch.FolderPath, knownFlags, CancellationToken.None);
        if (newUids.Count > 0 && targetFolder is not null)
            await workplace.Index.MoveMailLocationsAsync(workplace.MailboxId, batch.FolderPath, targetFolder.Path, newUids, CancellationToken.None);

        // The user does not want to see a deleted mail anymore, so no other mailbox of the account shall find it either:
        if (goesOutOfSight)
            await workplace.ForgetPlacesAsync(batch.FolderPath, batch.UidValidity, gonePlaces);
        else if (gonePlaces.Count > 0)
            await workplace.Index.RemoveMailLocationsAsync(workplace.MailboxId, batch.FolderPath, gonePlaces, CancellationToken.None);
    }

    /// <summary>
    /// Finds out which of the deleted mails still lie in another folder, where the AI would find them.
    /// </summary>
    /// <remarks>
    /// Only the server knows. At Gmail, a mail vanishes from all folders once it goes into the trash, and
    /// elsewhere, each folder has a copy of its own. So the index forgets the places which are gone, and the
    /// result tells of the others: the user wanted the mail deleted from certain folders only, AI Studio may
    /// not change anything there, or the server refused to take the mail out.
    /// </remarks>
    private async Task LookForDeletedMailsAsync(MailChangeWorkplace workplace)
    {
        if (this.uncheckedMailIds.Count is 0)
            return;

        var mailIds = this.uncheckedMailIds.ToList();
        var places = await workplace.Index.GetMailPlacesAsync(workplace.MailboxId, mailIds, CancellationToken.None);
        var remainingMailIds = new HashSet<string>(StringComparer.Ordinal);
        foreach (var folder in places.SelectMany(mail => mail.Locations).Where(location => location.FolderPath != workplace.DeletionFolder?.Path).ToLookup(location => location.FolderPath, location => location.Uid, StringComparer.Ordinal))
        {
            if (await workplace.FindRemainingMailsAsync(folder.Key, folder.ToList()) is { } remainingUids)
                remainingMailIds.UnionWith(places.Where(mail => mail.Locations.Any(location => location.FolderPath == folder.Key && remainingUids.Contains(location.Uid))).Select(mail => mail.MailId));
            else
                this.NeedsSync = true;
        }

        this.elsewhereMailIds.ExceptWith(mailIds);
        this.elsewhereMailIds.UnionWith(remainingMailIds);

        // The other folders of these mails have their turn with the next lease, if there is one:
        this.uncheckedMailIds.RemoveWhere(tally.IsFinished);
    }

    /// <summary>
    /// Tells the index a place of a mail it did not know. When it has forgotten the mail altogether, the next sync has to embed it again.
    /// </summary>
    private async Task LinkInIndexAsync(string mailId, MailLocationRecord location, MailChangeWorkplace workplace)
    {
        if (!await workplace.Index.AddMailLocationAsync(workplace.MailboxId, mailId, location, CancellationToken.None))
            this.NeedsSync = true;
    }

    /// <summary>
    /// Lets the index know how many mails lie in the changed folders now. What the next sync compares stays as it is.
    /// </summary>
    private static async Task UpdateFolderCountsAsync(MailChangeWorkplace workplace)
    {
        foreach (var folderPath in workplace.ChangedFolderPaths)
        {
            if (workplace.Folders.Find(folderPath) is not { } folder)
                continue;

            try
            {
                if (await workplace.GetStateAsync(folderPath) is { } state && state.UidValidity == folder.UidValidity)
                    await workplace.Index.UpsertMailFolderAsync(workplace.MailboxId, folder with { ServerMessageCount = state.MessageCount, ServerUnseenCount = state.UnseenCount }, CancellationToken.None);
            }
            catch (MailboxConnectionException exception) when (exception.Failure is MailboxConnectionFailure.SERVER_ERROR)
            {
                // The next sync asks again.
            }
        }
    }

    private void RecordAll(MailChangeStep step, IEnumerable<MailChangeItem> items, MailChangeResult result)
    {
        foreach (var item in items)
            this.Record(step, item, result);

        tally.Report(false);
    }

    private static bool CanCarryOut(MailChangeAction action, MailFolderForChanges folder) => action.MovesMails
        ? folder.CanMoveMails
        : (action.SetSeen is null || folder.KeepsSeenFlag) && (action.SetFlagged is null || folder.KeepsFlaggedFlag);
}