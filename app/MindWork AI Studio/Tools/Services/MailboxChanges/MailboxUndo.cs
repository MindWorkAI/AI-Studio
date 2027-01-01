using AIStudio.Tools.Databases.IndexStore;
using AIStudio.Tools.Databases.ProvenanceStore;

namespace AIStudio.Tools.Services.MailboxChanges;

/// <summary>
/// Changes mails back to what they were before another change.
/// </summary>
/// <remarks>
/// It is a change like any other, noted and settled in the same way, so it can break off anywhere and be
/// started again. The mails which are back are noted in the journal of the undone change, so the next
/// attempt leaves them out.
/// </remarks>
/// <param name="journal">The journal, which also tells what to undo.</param>
/// <param name="change">This change.</param>
/// <param name="undoneChangeId">The change to undo.</param>
/// <param name="earlierUndoIds">Earlier attempts to undo it, which may have broken off.</param>
/// <param name="mailIds">The mails which are to change back.</param>
/// <param name="reportProgress">Learns how far it has got.</param>
/// <param name="logger">The log.</param>
internal sealed class MailboxUndo(ProvenanceStoreClient journal, MailboxChange change, Guid undoneChangeId, IReadOnlyList<Guid> earlierUndoIds, IEnumerable<string> mailIds, Action<MailboxChangeProgress>? reportProgress, ILogger logger) : MailboxChangeRun(journal, change, new(mailIds, reportProgress), logger)
{
    /// <summary>
    /// One mail within a batch of the undone change.
    /// </summary>
    private readonly record struct EntryKey(Guid BatchId, long Uid);

    private readonly ProvenanceStoreClient journal = journal;

    /// <summary>
    /// The mails which had their turn, whether they changed back or not.
    /// </summary>
    private readonly HashSet<EntryKey> settledEntries = [];

    /// <summary>
    /// The mails which were as before already, since somebody else had set their flags back. The journal does not know it yet.
    /// </summary>
    private readonly HashSet<EntryKey> restoredEntries = [];

    /// <summary>
    /// In how many batches each mail still has to change back.
    /// </summary>
    private readonly Dictionary<string, int> openEntries = new(StringComparer.Ordinal);

    private IReadOnlyList<MailChangeBatch> batches = [];
    private MailChangeWorkplace? knownWorkplace;

    protected override async Task<IReadOnlyList<MailChangeStep>> PlanNextAsync(MailChangeWorkplace workplace)
    {
        //
        // Another change may have moved the same mails while somebody else had the connection, and the
        // journal then knows their new UIDs:
        //
        if (this.knownWorkplace != workplace)
        {
            await this.SettlePendingBatchesAsync(workplace);
            await this.ReadBatchesAsync();
            this.knownWorkplace = workplace;
        }

        while (true)
        {
            var nextBatches = this.GetNextBatches();
            if (nextBatches.Count is 0)
            {
                await this.NoteRestoredMailsAsync();
                return [];
            }

            var nextMailIds = nextBatches.SelectMany(batch => batch.Mails).Select(mail => mail.MailId).Distinct(StringComparer.Ordinal).ToList();
            var places = await workplace.Index.GetMailPlacesAsync(workplace.MailboxId, nextMailIds, CancellationToken.None);
            var plan = MailUndoPlan.Create(nextBatches, places, workplace.Folders, workplace.DeletionFolder);
            foreach (var undo in plan.Settled)
                this.Settle(new(undo.BatchId, undo.Mail.Uid), undo.Mail.MailId, undo.Result);

            if (plan.Steps.Count > 0)
                return plan.Steps;
        }
    }

    protected override void Record(MailChangeStep step, MailChangeItem item, MailChangeResult result)
    {
        if (step.UndoesBatchId is { } undoneBatchId && item.UndoesUid is { } undoneUid)
            this.Settle(new(undoneBatchId, undoneUid), item.MailId, result);

        // This was a batch of the undone change, cf. SettlePendingBatchesAsync. When it did change the mail, the mail still has to change back:
        else if (result is not MailChangeResult.CHANGED)
            this.Tally.Merge(item.MailId, result);
    }

    /// <summary>
    /// Finds out what became of the batches which nobody has looked after since, e.g., as AI Studio crashed.
    /// </summary>
    /// <remarks>
    /// What the undone change did not finish stays unfinished: a mail which was only copied so far is still where
    /// it was. An earlier attempt to undo it wanted the same as this one, though, so its moves get finished.
    /// </remarks>
    private async Task SettlePendingBatchesAsync(MailChangeWorkplace workplace)
    {
        foreach (var changeId in earlierUndoIds.Prepend(undoneChangeId))
            foreach (var batch in await this.journal.GetMailChangeBatchesAsync(changeId, MailChangeState.PENDING, CancellationToken.None))
                await this.SettleLaterAsync(await RecallAsync(batch, workplace), workplace, changeId != undoneChangeId);
    }

    /// <summary>
    /// Puts together what is known about a batch which was sent to the server a while ago.
    /// </summary>
    private static async Task<UnsettledMailChange> RecallAsync(MailChangeBatch batch, MailChangeWorkplace workplace)
    {
        var places = await workplace.Index.GetMailPlacesAsync(workplace.MailboxId, batch.Mails.Select(mail => mail.MailId).Distinct(StringComparer.Ordinal).ToList(), CancellationToken.None);
        var placesById = places.ToDictionary(mail => mail.MailId, StringComparer.Ordinal);
        var items = new List<MailChangeItem>();
        var flagsBefore = new Dictionary<long, MailFlags>();
        foreach (var entry in batch.Mails)
        {
            var mail = placesById.GetValueOrDefault(entry.MailId);
            var location = mail?.Locations.FirstOrDefault(location => location.FolderPath == batch.FolderPath && location.Uid == entry.Uid);
            items.Add(new(entry.MailId, entry.Uid) { ReceivedAtUtc = mail?.ReceivedAtUtc, IsIndexed = location is not null, UndoesUid = entry.UndoesUid });
            flagsBefore[entry.Uid] = new(entry.WasSeen, entry.WasFlagged, location?.Flags.IsAnswered is true);
        }

        return new(batch, items, flagsBefore);
    }

    private async Task ReadBatchesAsync()
    {
        this.batches = await this.journal.GetMailChangeBatchesAsync(undoneChangeId, MailChangeState.CHANGED, CancellationToken.None);
        this.openEntries.Clear();
        foreach (var batch in this.batches)
            foreach (var mail in batch.Mails.Where(mail => !this.settledEntries.Contains(new(batch.Id, mail.Uid))))
                this.openEntries[mail.MailId] = this.openEntries.GetValueOrDefault(mail.MailId) + 1;

        // Those which nothing is left to undo for, e.g., as the server never got to change them:
        foreach (var mailId in this.Tally.MailIds.Where(mailId => !this.Tally.IsFinished(mailId) && !this.openEntries.ContainsKey(mailId)))
        {
            this.Tally.Merge(mailId, MailChangeResult.ALREADY_DONE);
            this.Tally.Finish(mailId);
        }
    }

    private List<MailChangeBatch> GetNextBatches()
    {
        var nextBatches = new List<MailChangeBatch>();
        var mailCount = 0;
        foreach (var batch in this.batches)
        {
            var mails = batch.Mails.Where(mail => !this.settledEntries.Contains(new(batch.Id, mail.Uid))).ToList();
            if (mails.Count is 0)
                continue;

            nextBatches.Add(batch with { Mails = mails });
            mailCount += mails.Count;
            if (mailCount >= MAX_MAILS_PER_PLAN)
                break;
        }

        return nextBatches;
    }

    private void Settle(EntryKey key, string mailId, MailChangeResult result)
    {
        this.Tally.Merge(mailId, result);
        if (result is MailChangeResult.ALREADY_DONE)
            this.restoredEntries.Add(key);

        // The same mail may have changed back in several folders at once:
        if (!this.settledEntries.Add(key) || !this.openEntries.TryGetValue(mailId, out var openEntryCount))
            return;

        this.openEntries[mailId] = openEntryCount - 1;
        if (openEntryCount is 1)
            this.Tally.Finish(mailId);
    }

    private async Task NoteRestoredMailsAsync()
    {
        foreach (var batch in this.restoredEntries.GroupBy(entry => entry.BatchId))
            await this.journal.SettleMailChangeBatchAsync(batch.Key, batch.ToDictionary(entry => entry.Uid, _ => new MailChangeOutcome(MailChangeState.UNDONE)), CancellationToken.None);

        this.restoredEntries.Clear();
    }
}