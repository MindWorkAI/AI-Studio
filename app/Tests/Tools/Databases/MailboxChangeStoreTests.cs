using AIStudio.Tools.Databases.ProvenanceStore;

using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace AIStudio.Tests.Tools.Databases;

/// <summary>
/// Checks the journal of what AI Studio changed in mailboxes, which undoing relies on.
/// </summary>
/// <remarks>
/// Nothing on the server tells what AI Studio changed there. What the journal loses, nobody can undo.
/// </remarks>
[TestFixture]
public sealed class MailboxChangeStoreTests
{
    private const string MAILBOX_ID = "3e7a1c94-5b2d-4f8e-a6c0-9d1b2e3f4a5c";
    private const string OTHER_MAILBOX_ID = "8b4d2f61-0c9e-4a37-b5d8-7e6f5a4b3c2d";
    private const string ARCHIVE = "Archiv/Prüfung März";

    private static readonly DateTimeOffset CREATED = new(2026, 12, 31, 10, 0, 0, TimeSpan.Zero);
    private static readonly CancellationToken TOKEN = CancellationToken.None;

    private TemporaryProvenanceStore store = null!;

    private ProvenanceStoreClient Client => this.store.Client;

    [SetUp]
    public async Task CreateStoreAsync() => this.store = await TemporaryProvenanceStore.CreateAsync();

    [TearDown]
    public async Task DeleteStoreAsync() => await this.store.DisposeAsync();

    /// <remarks>
    /// This is what a crash in the middle of a step leaves behind.
    /// </remarks>
    [Test]
    public async Task AStepIsNotedBeforeItsOutcomeIsKnown()
    {
        var change = Change(Guid.NewGuid(), MailChangeAction.MoveTo(ARCHIVE));
        var firstBatch = Batch(change.Action, Mail("a", 1), Mail("ł", 2) with { WasSeen = true, WasFlagged = true });
        var secondBatch = Batch(change.Action, Mail("c", 3));
        var isKept = await this.Client.BeginMailboxChangeAsync(change, TOKEN);
        await this.Client.BeginMailChangeBatchAsync(change.Id, firstBatch, TOKEN);
        await this.Client.BeginMailChangeBatchAsync(change.Id, secondBatch, TOKEN);
        await this.Client.SettleMailChangeBatchAsync(secondBatch.Id, Outcomes(MailChangeState.CHANGED, 3), TOKEN);

        var pending = await this.Client.GetMailChangeBatchesAsync(change.Id, MailChangeState.PENDING, TOKEN);
        var overview = (await this.Client.GetMailboxChangesAsync(change.OwnerId, TOKEN)).Single();
        using (Assert.EnterMultipleScope())
        {
            Assert.That(isKept, Is.True);
            Assert.That(overview.Change, Is.EqualTo(change));
            Assert.That(overview.MailCounts, Is.EquivalentTo(new Dictionary<MailChangeState, int> { [MailChangeState.PENDING] = 2, [MailChangeState.CHANGED] = 1 }));
            Assert.That(overview.UndoableCount, Is.EqualTo(3));
            Assert.That(pending.Single() with { Mails = firstBatch.Mails }, Is.EqualTo(firstBatch));
            Assert.That(pending.Single().Mails, Is.EqualTo(firstBatch.Mails));
        }
    }

    [Test]
    public async Task ASettledStepTellsWhereItsMailsWent()
    {
        var change = Change(Guid.NewGuid(), MailChangeAction.MoveTo(ARCHIVE));
        var batch = Batch(change.Action, Mail("a", 1), Mail("b", 2), Mail("c", 3), Mail("d", 4));
        await this.Client.BeginMailboxChangeAsync(change, TOKEN);
        await this.Client.BeginMailChangeBatchAsync(change.Id, batch, TOKEN);
        await this.Client.SettleMailChangeBatchAsync(batch.Id, new Dictionary<long, MailChangeOutcome>
        {
            [1] = new(MailChangeState.CHANGED, 41),
            [2] = new(MailChangeState.NOT_CHANGED),
            [3] = new(MailChangeState.NOT_FOUND),
        }, TOKEN);

        var changed = await this.Client.GetMailChangeBatchesAsync(change.Id, MailChangeState.CHANGED, TOKEN);
        var pending = await this.Client.GetMailChangeBatchesAsync(change.Id, MailChangeState.PENDING, TOKEN);
        using (Assert.EnterMultipleScope())
        {
            Assert.That(changed.Single().Mails, Is.EqualTo(new[] { Mail("a", 1) with { State = MailChangeState.CHANGED, NewUid = 41 } }));
            Assert.That(pending.Single().Mails, Is.EqualTo(new[] { Mail("d", 4) }), "Nobody said what became of it.");
        }
    }

    [Test]
    public async Task ChangingAMailBackIsNotedAtTheOriginalChange()
    {
        var ownerId = Guid.NewGuid();
        var change = Change(ownerId, MailChangeAction.MoveTo(ARCHIVE));
        var batch = Batch(change.Action, Mail("a", 1), Mail("b", 2), Mail("c", 3));
        await this.Client.BeginMailboxChangeAsync(change, TOKEN);
        await this.Client.BeginMailChangeBatchAsync(change.Id, batch, TOKEN);
        await this.Client.SettleMailChangeBatchAsync(batch.Id, new Dictionary<long, MailChangeOutcome>
        {
            [1] = new(MailChangeState.CHANGED, 41),
            [2] = new(MailChangeState.CHANGED, 42),
            [3] = new(MailChangeState.CHANGED, 43),
        }, TOKEN);

        var undo = new MailboxChange(Guid.NewGuid(), ownerId, MAILBOX_ID, change.Action, CREATED.AddMinutes(1), change.Id);
        var undoBatch = Batch(MailChangeAction.MoveTo("INBOX"), Mail("a", 41) with { UndoesUid = 1 }, Mail("b", 42) with { UndoesUid = 2 }) with { FolderPath = ARCHIVE, UndoesBatchId = batch.Id };
        await this.Client.BeginMailboxChangeAsync(undo, TOKEN);
        await this.Client.BeginMailChangeBatchAsync(undo.Id, undoBatch, TOKEN);
        await this.Client.SettleMailChangeBatchAsync(undoBatch.Id, new Dictionary<long, MailChangeOutcome>
        {
            [41] = new(MailChangeState.CHANGED, 8),
            [42] = new(MailChangeState.NOT_CHANGED),
        }, TOKEN);

        var overviews = await this.Client.GetMailboxChangesAsync(ownerId, TOKEN);
        using (Assert.EnterMultipleScope())
        {
            Assert.That(overviews.Select(overview => overview.Change), Is.EqualTo(new[] { change, undo }));
            Assert.That(overviews[0].MailCounts, Is.EquivalentTo(new Dictionary<MailChangeState, int> { [MailChangeState.UNDONE] = 1, [MailChangeState.CHANGED] = 2 }));
            Assert.That(overviews[0].UndoableCount, Is.EqualTo(2), "The one the server did not change back can be tried again.");
        }
    }

    /// <remarks>
    /// The mail went from the inbox into the archive and from there into another folder. Undoing the
    /// second move puts it back into the archive, where the server gives it a new UID.
    /// </remarks>
    [Test]
    public async Task AnEarlierMoveLearnsTheNewUidOfAMailWhichCameBack()
    {
        var ownerId = Guid.NewGuid();
        var first = Change(ownerId, MailChangeAction.MoveTo(ARCHIVE));
        var firstBatch = Batch(first.Action, Mail("a", 1), Mail("b", 2));
        var second = Change(ownerId, MailChangeAction.MoveTo("日本"));
        var secondBatch = Batch(second.Action, Mail("a", 41)) with { FolderPath = ARCHIVE, UidValidity = 9, TargetUidValidity = 5 };
        var undo = Change(ownerId, second.Action) with { UndoesChangeId = second.Id };
        var undoBatch = Batch(MailChangeAction.MoveTo(ARCHIVE), Mail("a", 17) with { UndoesUid = 41 }) with { FolderPath = "日本", UidValidity = 5, UndoesBatchId = secondBatch.Id };
        await MoveAsync(first, firstBatch, new() { [1] = new(MailChangeState.CHANGED, 41), [2] = new(MailChangeState.CHANGED, 42) });
        await MoveAsync(second, secondBatch, new() { [41] = new(MailChangeState.CHANGED, 17) });
        await MoveAsync(undo, undoBatch, new() { [17] = new(MailChangeState.CHANGED, 58) });

        var mails = (await this.Client.GetMailChangeBatchesAsync(first.Id, MailChangeState.CHANGED, TOKEN)).Single().Mails;
        Assert.That(mails.Select(mail => mail.NewUid), Is.EqualTo(new long?[] { 58, 42 }));
        return;

        async Task MoveAsync(MailboxChange change, MailChangeBatch batch, Dictionary<long, MailChangeOutcome> outcomes)
        {
            await this.Client.BeginMailboxChangeAsync(change, TOKEN);
            await this.Client.BeginMailChangeBatchAsync(change.Id, batch, TOKEN);
            await this.Client.SettleMailChangeBatchAsync(batch.Id, outcomes, TOKEN);
        }
    }

    [Test]
    public async Task MarkingKeepsWhichFlagsChanged()
    {
        var change = Change(Guid.NewGuid(), MailChangeAction.Mark(null, false));
        await this.Client.BeginMailboxChangeAsync(change, TOKEN);

        var overview = (await this.Client.GetMailboxChangesAsync(change.OwnerId, TOKEN)).Single();
        using (Assert.EnterMultipleScope())
        {
            Assert.That(overview.Change.Action, Is.EqualTo(MailChangeAction.Mark(null, false)));
            Assert.That(overview.UndoableCount, Is.Zero);
            Assert.That(() => MailChangeAction.Mark(null, null), Throws.ArgumentException);
        }
    }

    /// <remarks>
    /// The steps only move mails. Whether the user wanted them deleted is known to the change alone.
    /// </remarks>
    [Test]
    public async Task ADeletionIsToldApartFromAMoveIntoTheSameFolder()
    {
        var ownerId = Guid.NewGuid();
        var deletion = Change(ownerId, MailChangeAction.DeleteInto(ARCHIVE));
        var move = Change(ownerId, MailChangeAction.MoveTo(ARCHIVE)) with { CreatedAtUtc = CREATED.AddMinutes(1) };
        await this.Client.BeginMailboxChangeAsync(deletion, TOKEN);
        await this.Client.BeginMailboxChangeAsync(move, TOKEN);

        using (Assert.EnterMultipleScope())
        {
            Assert.That((await this.Client.GetMailboxChangesAsync(ownerId, TOKEN)).Select(overview => overview.Change), Is.EqualTo(new[] { deletion, move }));
            await Assert.ThatAsync(() => this.Client.BeginMailboxChangeAsync(Change(ownerId, MailChangeAction.Delete()), TOKEN), Throws.ArgumentException, "Nobody could undo it without knowing the folder.");
        }
    }

    [Test]
    public async Task AChangeFromBeforeTheAIDeletedMailsIsNoDeletion()
    {
        var ownerId = Guid.NewGuid();
        await using (var context = this.store.CreateContext())
        {
            await context.GetService<IMigrator>().MigrateAsync("20261231000000_MailboxChanges");
            await context.Database.ExecuteSqlAsync($"INSERT INTO mailbox_changes (id, owner_id, mailbox_id, target_folder_path, created_at_utc) VALUES ({Guid.NewGuid().ToString()}, {ownerId.ToString()}, {MAILBOX_ID}, {ARCHIVE}, '2026-12-31T10:00:00.0000000+00:00')");
        }

        await this.store.MigrateAsync();
        var change = (await this.Client.GetMailboxChangesAsync(ownerId, TOKEN)).Single().Change;
        Assert.That(change.Action, Is.EqualTo(MailChangeAction.MoveTo(ARCHIVE)));
    }

    [Test]
    public async Task DeletingAChatTakesItsChangesAlong()
    {
        var deleted = Change(Guid.NewGuid(), MailChangeAction.MoveTo("Überraschung für Erika"));
        var kept = Change(Guid.NewGuid(), MailChangeAction.MoveTo(ARCHIVE));
        foreach (var change in new[] { deleted, kept })
        {
            await this.Client.BeginMailboxChangeAsync(change, TOKEN);
            await this.Client.BeginMailChangeBatchAsync(change.Id, Batch(change.Action, Mail("a", 1)), TOKEN);
        }

        var deletedCount = await this.Client.DeleteMailboxChangesAsync([deleted.OwnerId], TOKEN);
        var owners = await this.Client.GetMailboxChangeOwnerIdsAsync(TOKEN);
        await using var context = this.store.CreateContext();
        using (Assert.EnterMultipleScope())
        {
            Assert.That(deletedCount, Is.EqualTo(1));
            Assert.That(owners, Is.EqualTo(new[] { kept.OwnerId }));
            Assert.That(context.MailChangeBatches.Count(), Is.EqualTo(1), "The steps go with their change.");
            Assert.That(context.MailChangeEntries.Count(), Is.EqualTo(1), "So do the mails.");
        }
    }

    [Test]
    public async Task WhatBeganAfterAMomentStays()
    {
        var change = Change(Guid.NewGuid(), MailChangeAction.MoveTo(ARCHIVE));
        await this.Client.BeginMailboxChangeAsync(change, TOKEN);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(await this.Client.DeleteMailboxChangesAsync([change.OwnerId], TOKEN, CREATED), Is.Zero);
            Assert.That(await this.Client.DeleteMailboxChangesAsync([change.OwnerId], TOKEN, CREATED.AddSeconds(1)), Is.EqualTo(1));
        }
    }

    [Test]
    public async Task WithoutAStoreNoChangeMayBegin()
    {
        var standIn = new NoProvenanceStoreClient("SQLite", "Not there.");
        var change = Change(Guid.NewGuid(), MailChangeAction.MoveTo(ARCHIVE));

        using (Assert.EnterMultipleScope())
        {
            Assert.That(await standIn.BeginMailboxChangeAsync(change, TOKEN), Is.False);
            await Assert.ThatAsync(() => standIn.BeginMailChangeBatchAsync(change.Id, Batch(change.Action, Mail("a", 1)), TOKEN), Throws.InvalidOperationException);
            await Assert.ThatAsync(() => standIn.RenameMailFolderAsync([MAILBOX_ID], new(ARCHIVE, "Archiv/Ablage", '/'), TOKEN), Throws.InvalidOperationException, "Nobody could undo the earlier changes of that folder.");
        }
    }

    [Test]
    public async Task TheChangesOfEveryChatFollowARenamedFolder()
    {
        var move = Change(Guid.NewGuid(), MailChangeAction.MoveTo(ARCHIVE));
        var moveBatch = Batch(move.Action, Mail("a", 1));
        var deletion = Change(Guid.NewGuid(), MailChangeAction.DeleteInto("Papierkorb")) with { MailboxId = OTHER_MAILBOX_ID };
        var deletionBatch = Batch(MailChangeAction.MoveTo("Papierkorb"), Mail("b", 2)) with { FolderPath = ARCHIVE + "/2026" };
        var mark = Change(Guid.NewGuid(), MailChangeAction.Mark(true, null));
        var markBatch = Batch(mark.Action, Mail("c", 3)) with { FolderPath = ARCHIVE, TargetUidValidity = null, TargetUidNext = null };
        var stranger = Change(Guid.NewGuid(), MailChangeAction.MoveTo(ARCHIVE)) with { MailboxId = "f0e1d2c3-b4a5-4968-8776-655443322110" };
        var strangerBatch = Batch(stranger.Action, Mail("d", 4)) with { FolderPath = ARCHIVE };
        await NoteAsync(move, moveBatch);
        await NoteAsync(deletion, deletionBatch);
        await NoteAsync(mark, markBatch);
        await NoteAsync(stranger, strangerBatch);

        await this.Client.RenameMailFolderAsync([MAILBOX_ID, OTHER_MAILBOX_ID], new(ARCHIVE, "Archiv/Ablage", '/'), TOKEN);

        using (Assert.EnterMultipleScope())
        {
            await AssertNotedAsync(move with { Action = MailChangeAction.MoveTo("Archiv/Ablage") }, moveBatch with { Action = MailChangeAction.MoveTo("Archiv/Ablage") });
            await AssertNotedAsync(deletion, deletionBatch with { FolderPath = "Archiv/Ablage/2026" });
            await AssertNotedAsync(mark, markBatch with { FolderPath = "Archiv/Ablage" });
            await AssertNotedAsync(stranger, strangerBatch);
        }

        return;

        async Task NoteAsync(MailboxChange change, MailChangeBatch batch)
        {
            await this.Client.BeginMailboxChangeAsync(change, TOKEN);
            await this.Client.BeginMailChangeBatchAsync(change.Id, batch, TOKEN);
        }

        async Task AssertNotedAsync(MailboxChange change, MailChangeBatch batch)
        {
            var notedBatch = (await this.Client.GetMailChangeBatchesAsync(change.Id, MailChangeState.PENDING, TOKEN)).Single();
            Assert.That((await this.Client.GetMailboxChangesAsync(change.OwnerId, TOKEN)).Single().Change, Is.EqualTo(change));
            Assert.That(notedBatch with { Mails = batch.Mails }, Is.EqualTo(batch));
        }
    }

    private static MailboxChange Change(Guid ownerId, MailChangeAction action) => new(Guid.NewGuid(), ownerId, MAILBOX_ID, action, CREATED);

    private static MailChangeBatch Batch(MailChangeAction action, params MailChangeEntry[] mails) => new(Guid.NewGuid(), "INBOX", 7, action, 9, 41, null, mails);

    private static MailChangeEntry Mail(string mailId, long uid) => new(mailId, uid, false, false);

    private static Dictionary<long, MailChangeOutcome> Outcomes(MailChangeState state, params long[] uids) => uids.ToDictionary(uid => uid, _ => new MailChangeOutcome(state));
}