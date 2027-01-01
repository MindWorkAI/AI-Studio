using AIStudio.Tools.Mail;

using Microsoft.EntityFrameworkCore;

namespace AIStudio.Tools.Databases.ProvenanceStore;

public sealed partial class SqliteProvenanceStoreClientImplementation
{
    public override Task<bool> BeginMailboxChangeAsync(MailboxChange change, CancellationToken token) => Task.Run(async () =>
    {
        if (change.Action is { IsDeletion: true, TargetFolderPath: null })
            throw new ArgumentException("A deletion is noted once its folder is known, or nobody could undo it.", nameof(change));

        await using var context = this.CreateContext();
        context.MailboxChanges.Add(new MailboxChangeEntity
        {
            Id = ToKey(change.Id),
            OwnerId = ToKey(change.OwnerId),
            MailboxId = change.MailboxId,
            SetSeen = change.Action.SetSeen,
            SetFlagged = change.Action.SetFlagged,
            TargetFolderPath = change.Action.TargetFolderPath,
            IsDeletion = change.Action.IsDeletion,
            CreatedAtUtc = change.CreatedAtUtc,
            UndoesChangeId = change.UndoesChangeId is { } undoesChangeId ? ToKey(undoesChangeId) : null,
        });

        await context.SaveChangesAsync(token);
        return true;
    }, token);

    public override Task BeginMailChangeBatchAsync(Guid changeId, MailChangeBatch batch, CancellationToken token) => Task.Run(async () =>
    {
        var changeKey = ToKey(changeId);
        await using var context = this.CreateContext();
        await using var transaction = await context.Database.BeginTransactionAsync(token);

        var lastPosition = await context.MailChangeBatches.Where(entity => entity.ChangeId == changeKey).MaxAsync(entity => (int?)entity.Position, token);
        context.MailChangeBatches.Add(new MailChangeBatchEntity
        {
            Id = ToKey(batch.Id),
            ChangeId = changeKey,
            Position = lastPosition + 1 ?? 0,
            FolderPath = batch.FolderPath,
            UidValidity = batch.UidValidity,
            SetSeen = batch.Action.SetSeen,
            SetFlagged = batch.Action.SetFlagged,
            TargetFolderPath = batch.Action.TargetFolderPath,
            TargetUidValidity = batch.TargetUidValidity,
            TargetUidNext = batch.TargetUidNext,
            UndoesBatchId = batch.UndoesBatchId is { } undoesBatchId ? ToKey(undoesBatchId) : null,
            Mails = batch.Mails.Select(mail => new MailChangeEntryEntity
            {
                Uid = mail.Uid,
                MailId = mail.MailId,
                WasSeen = mail.WasSeen,
                WasFlagged = mail.WasFlagged,
                State = mail.State.ToString(),
                NewUid = mail.NewUid,
                UndoesUid = mail.UndoesUid,
            }).ToList(),
        });

        await context.SaveChangesAsync(token);
        await transaction.CommitAsync(token);
    }, token);

    public override Task SettleMailChangeBatchAsync(Guid batchId, IReadOnlyDictionary<long, MailChangeOutcome> outcomes, CancellationToken token) => Task.Run(async () =>
    {
        var batchKey = ToKey(batchId);
        await using var context = this.CreateContext();
        await using var transaction = await context.Database.BeginTransactionAsync(token);

        var batch = await context.MailChangeBatches.Include(entity => entity.Mails).FirstOrDefaultAsync(entity => entity.Id == batchKey, token);
        if (batch is null)
            return;

        var undoneMails = new List<MailChangeEntryEntity>();
        foreach (var mail in batch.Mails)
        {
            if (!outcomes.TryGetValue(mail.Uid, out var outcome))
                continue;

            mail.State = outcome.State.ToString();
            mail.NewUid = outcome.NewUid;
            if (outcome.State is MailChangeState.CHANGED && mail.UndoesUid is not null)
                undoneMails.Add(mail);
        }

        await context.SaveChangesAsync(token);
        if (batch.UndoesBatchId is { } undoesBatchKey && undoneMails.Count > 0)
        {
            var undoneUids = undoneMails.Select(mail => mail.UndoesUid!.Value).ToList();
            await context.MailChangeEntries
                .Where(mail => mail.BatchId == undoesBatchKey && undoneUids.Contains(mail.Uid))
                .ExecuteUpdateAsync(setters => setters.SetProperty(mail => mail.State, nameof(MailChangeState.UNDONE)), token);

            // Whichever earlier change had moved these mails into the folder they are back in now:
            var mailboxId = await context.MailboxChanges.Where(change => change.Id == batch.ChangeId).Select(change => change.MailboxId).SingleAsync(token);
            var earlierBatches = context.MailChangeBatches
                .Where(earlierBatch => earlierBatch.Id != batchKey && earlierBatch.TargetFolderPath == batch.TargetFolderPath && earlierBatch.TargetUidValidity == batch.TargetUidValidity)
                .Join(context.MailboxChanges.Where(change => change.MailboxId == mailboxId), earlierBatch => earlierBatch.ChangeId, change => change.Id, (earlierBatch, _) => earlierBatch.Id);

            var movedMails = await context.MailChangeEntries
                .Where(mail => mail.NewUid != null && undoneUids.Contains(mail.NewUid.Value))
                .Join(earlierBatches, mail => mail.BatchId, earlierBatchKey => earlierBatchKey, (mail, _) => mail)
                .ToListAsync(token);

            var newUids = undoneMails.GroupBy(mail => mail.UndoesUid!.Value).ToDictionary(mails => mails.Key, mails => mails.First().NewUid);
            foreach (var mail in movedMails)
                mail.NewUid = newUids[mail.NewUid!.Value] ?? mail.NewUid;

            await context.SaveChangesAsync(token);
        }

        await transaction.CommitAsync(token);
    }, token);

    public override Task<IReadOnlyList<MailboxChangeOverview>> GetMailboxChangesAsync(Guid ownerId, CancellationToken token) => Task.Run<IReadOnlyList<MailboxChangeOverview>>(async () =>
    {
        var ownerKey = ToKey(ownerId);
        await using var context = this.CreateContext();
        var changes = await context.MailboxChanges
            .AsNoTracking()
            .Where(change => change.OwnerId == ownerKey)
            .OrderBy(change => change.CreatedAtUtc)
            .ToListAsync(token);

        if (changes.Count is 0)
            return [];

        var changeKeys = changes.Select(change => change.Id).ToList();
        var counts = (await context.MailChangeBatches
                .Where(batch => changeKeys.Contains(batch.ChangeId))
                .Join(context.MailChangeEntries, batch => batch.Id, mail => mail.BatchId, (batch, mail) => new { batch.ChangeId, mail.State, mail.MailId })
                .GroupBy(mail => new { mail.ChangeId, mail.State })
                .Select(group => new { group.Key.ChangeId, group.Key.State, Count = group.Select(mail => mail.MailId).Distinct().Count() })
                .ToListAsync(token))
            .ToLookup(count => count.ChangeId, StringComparer.Ordinal);

        return changes.Select(change => new MailboxChangeOverview(ToMailboxChange(change), counts[change.Id]
            .Where(count => Enum.TryParse<MailChangeState>(count.State, out _))
            .ToDictionary(count => Enum.Parse<MailChangeState>(count.State), count => count.Count))).ToList();
    }, token);

    public override Task<IReadOnlyList<MailChangeBatch>> GetMailChangeBatchesAsync(Guid changeId, MailChangeState state, CancellationToken token) => Task.Run<IReadOnlyList<MailChangeBatch>>(async () =>
    {
        var changeKey = ToKey(changeId);
        var stateName = state.ToString();
        await using var context = this.CreateContext();
        var batches = await context.MailChangeBatches
            .AsNoTracking()
            .Include(batch => batch.Mails.Where(mail => mail.State == stateName).OrderBy(mail => mail.Uid))
            .Where(batch => batch.ChangeId == changeKey && batch.Mails.Any(mail => mail.State == stateName))
            .OrderBy(batch => batch.Position)
            .ToListAsync(token);

        return batches.Select(batch => new MailChangeBatch(
            Guid.Parse(batch.Id),
            batch.FolderPath,
            batch.UidValidity,
            ToMailChangeAction(batch.SetSeen, batch.SetFlagged, batch.TargetFolderPath),
            batch.TargetUidValidity,
            batch.TargetUidNext,
            batch.UndoesBatchId is null ? null : Guid.Parse(batch.UndoesBatchId),
            batch.Mails.Select(mail => new MailChangeEntry(mail.MailId, mail.Uid, mail.WasSeen, mail.WasFlagged, state, mail.NewUid, mail.UndoesUid)).ToList())).ToList();
    }, token);

    /// <inheritdoc />
    /// <remarks>
    /// Many changes name few folders. So the paths are looked at once each, and nothing compares them with
    /// the wildcards of SQL, which a folder name may contain.
    /// </remarks>
    public override Task RenameMailFolderAsync(IReadOnlyCollection<string> mailboxIds, MailFolderRename rename, CancellationToken token) => Task.Run(async () =>
    {
        var mailboxKeys = mailboxIds.Distinct(StringComparer.Ordinal).ToList();
        await using var context = this.CreateContext();
        await using var transaction = await context.Database.BeginTransactionAsync(token);

        var changes = context.MailboxChanges.Where(change => mailboxKeys.Contains(change.MailboxId));
        var changeKeys = changes.Select(change => change.Id);
        var batches = context.MailChangeBatches.Where(batch => changeKeys.Contains(batch.ChangeId));

        var targetPaths = changes.Select(change => change.TargetFolderPath).Union(batches.Select(batch => batch.TargetFolderPath)).Where(path => path != null).Select(path => path!);
        foreach (var path in await FindAffectedAsync(targetPaths))
        {
            var newPath = rename.GetNewPath(path);
            await changes.Where(change => change.TargetFolderPath == path).ExecuteUpdateAsync(setters => setters.SetProperty(change => change.TargetFolderPath, newPath), token);
            await batches.Where(batch => batch.TargetFolderPath == path).ExecuteUpdateAsync(setters => setters.SetProperty(batch => batch.TargetFolderPath, newPath), token);
        }

        foreach (var path in await FindAffectedAsync(batches.Select(batch => batch.FolderPath)))
        {
            var newPath = rename.GetNewPath(path);
            await batches.Where(batch => batch.FolderPath == path).ExecuteUpdateAsync(setters => setters.SetProperty(batch => batch.FolderPath, newPath), token);
        }

        await transaction.CommitAsync(token);
        return;

        async Task<IReadOnlyList<string>> FindAffectedAsync(IQueryable<string> paths) => (await paths.Distinct().ToListAsync(token)).Where(rename.Affects).ToList();
    }, token);

    /// <inheritdoc />
    /// <remarks>
    /// The steps and mails of a change go along with it, by their foreign keys.
    /// </remarks>
    public override Task<int> DeleteMailboxChangesAsync(IReadOnlyCollection<Guid> ownerIds, CancellationToken token, DateTimeOffset? createdBefore = null) => Task.Run(async () =>
    {
        if (ownerIds.Count is 0)
            return 0;

        var ownerKeys = ownerIds.Select(ToKey).Distinct().ToList();
        await using var context = this.CreateContext();
        var changes = context.MailboxChanges.Where(change => ownerKeys.Contains(change.OwnerId));
        if (createdBefore is { } moment)
            changes = changes.Where(change => change.CreatedAtUtc < moment);

        return await changes.ExecuteDeleteAsync(token);
    }, token);

    public override Task<IReadOnlyList<Guid>> GetMailboxChangeOwnerIdsAsync(CancellationToken token) => Task.Run<IReadOnlyList<Guid>>(async () =>
    {
        await using var context = this.CreateContext();
        var ownerKeys = await context.MailboxChanges.Select(change => change.OwnerId).Distinct().ToListAsync(token);
        return ownerKeys.Select(Guid.Parse).ToList();
    }, token);

    private static MailboxChange ToMailboxChange(MailboxChangeEntity change) => new(
        Guid.Parse(change.Id),
        Guid.Parse(change.OwnerId),
        change.MailboxId,
        change is { IsDeletion: true, TargetFolderPath: { } deletionFolderPath } ? MailChangeAction.DeleteInto(deletionFolderPath) : ToMailChangeAction(change.SetSeen, change.SetFlagged, change.TargetFolderPath),
        change.CreatedAtUtc,
        change.UndoesChangeId is null ? null : Guid.Parse(change.UndoesChangeId));

    private static MailChangeAction ToMailChangeAction(bool? setSeen, bool? setFlagged, string? targetFolderPath) => targetFolderPath is null ? MailChangeAction.Mark(setSeen, setFlagged) : MailChangeAction.MoveTo(targetFolderPath);
}