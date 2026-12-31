using AIStudio.Settings.DataModel;
using AIStudio.Tools.Databases.ProvenanceStore;
using AIStudio.Tools.Services.Indexing;
using AIStudio.Tools.Services.MailboxChanges;

namespace AIStudio.Tests.Tools.Mail;

/// <summary>
/// Checks that changes in a mailbox reach the named mails only, that the index follows, and that nothing gets lost when the connection breaks.
/// </summary>
/// <remarks>
/// In the app, these are real mails, and there may be tens of thousands of them. Each test here ends with
/// a server, an index, and a journal which agree with each other.
/// </remarks>
[TestFixture]
public sealed class MailboxChangeServiceTests
{
    private const string PROJECTS = "Projekte";

    private static readonly CancellationToken TOKEN = CancellationToken.None;

    private static readonly MailChangeAction TO_PROJECTS = MailChangeAction.MoveTo(PROJECTS);

    [Test]
    public async Task ManyMailsMoveInBatchesAndNothingIsEmbeddedAgain([Values(ChangeableMailbox.WITH_MOVE, ChangeableMailbox.WITHOUT_MOVE)] string capabilities, [Values] bool tellsNewUids)
    {
        await using var mailbox = await ChangeableMailbox.CreateAsync(capabilities, 200);
        await mailbox.SyncAsync();
        mailbox.Sync.Mailbox.TellsNewUids = tellsNewUids || capabilities == ChangeableMailbox.WITHOUT_MOVE;

        var namesBefore = mailbox.Sync.Inbox.Mails.Select(mail => mail.Name).ToList();
        var mailIds = await mailbox.GetMailIdsInAsync("INBOX");
        var preview = await mailbox.PreviewAsync(TO_PROJECTS, mailIds);
        var outcome = await mailbox.ChangeAsync(TO_PROJECTS, mailIds);
        var batches = await mailbox.Journal.GetMailChangeBatchesAsync(outcome.ChangeId!.Value, MailChangeState.CHANGED, TOKEN);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(preview.ChangeableMailIds, Is.EqualTo(mailIds));
            Assert.That(preview.Unchanged, Is.Empty);
            Assert.That(preview.LeavingIndexCount, Is.Zero);
            Assert.That(preview.IsTargetAvailable, Is.True);
            Assert.That(outcome.Status, Is.EqualTo(MailboxChangeStatus.DONE));
            Assert.That(outcome.Count(MailChangeResult.CHANGED), Is.EqualTo(202));
            Assert.That(outcome.IsSyncRequested, Is.False);
            Assert.That(mailbox.Sync.Inbox.Mails, Is.Empty);
            Assert.That(mailbox.Sync.Projects.Mails.Select(mail => mail.Name), Is.EqualTo(namesBefore.Prepend("schedule")));
            Assert.That(batches.Select(batch => batch.Mails.Count), Is.EqualTo(new[] { 90, 90, 22 }));
            Assert.That(batches.SelectMany(batch => batch.Mails).Select(mail => mail.NewUid), Is.EquivalentTo(mailbox.Sync.Projects.Mails.Skip(1).Select(mail => mail.Uid)));
            await mailbox.AssertIndexFitsAsync(mailbox.Sync.Inbox, mailbox.Sync.Projects);
            await mailbox.AssertSyncFindsNothingAsync();
        }
    }

    /// <remarks>
    /// Otherwise, a sync could take a batch for mails which are gone, and ask the user about them.
    /// </remarks>
    [Test]
    public void ABatchStaysBelowTheGuardAgainstMassRemovals() => Assert.That(MailboxChangeRun.MAX_MAILS_PER_BATCH, Is.LessThan(IndexRemovalGuard.MIN_REMOVAL_COUNT));

    [TestCase("")]
    [TestCase(" MOVE")]
    public async Task AServerWhichCannotMoveSafelyMovesNothingButMarks(string moreCapabilities)
    {
        await using var mailbox = await ChangeableMailbox.CreateAsync(MailboxSync.CAPABILITIES + moreCapabilities, 3);
        await mailbox.SyncAsync();
        var mailIds = await mailbox.GetMailIdsInAsync("INBOX");
        var moved = await mailbox.ChangeAsync(TO_PROJECTS, mailIds);
        var marked = await mailbox.ChangeAsync(MailChangeAction.Mark(true, null), mailIds);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(moved.Status, Is.EqualTo(MailboxChangeStatus.MOVING_NOT_SUPPORTED));
            Assert.That(moved.ChangeId, Is.Null);
            Assert.That(moved.Count(MailChangeResult.NOT_REACHED), Is.EqualTo(5));
            Assert.That(mailbox.Sync.Projects.Mails, Has.Count.EqualTo(1));
            Assert.That(marked.Status, Is.EqualTo(MailboxChangeStatus.DONE));
            Assert.That(marked.Count(MailChangeResult.CHANGED), Is.EqualTo(3));
            Assert.That(marked.Count(MailChangeResult.ALREADY_DONE), Is.EqualTo(2));
            await mailbox.AssertIndexFitsAsync(mailbox.Sync.Inbox, mailbox.Sync.Projects);
        }
    }

    [Test]
    public async Task MarkingReachesAMailWhereverItLies()
    {
        await using var mailbox = await ChangeableMailbox.CreateAsync();
        mailbox.Sync.Inbox.Add("invitation", string.Empty);
        mailbox.Sync.Projects.Add("invitation", string.Empty);
        await mailbox.SyncAsync();

        var outcome = await mailbox.ChangeAsync(MailChangeAction.Mark(true, true), await mailbox.FindMailsAsync("invitation", "offer"));
        using (Assert.EnterMultipleScope())
        {
            Assert.That(outcome.Count(MailChangeResult.CHANGED), Is.EqualTo(2));
            Assert.That(mailbox.Sync.Inbox.Mails.Select(mail => mail.Flags), Is.EqualTo(new[] { @"\Flagged \Seen", @"\Seen", @"\Flagged \Seen" }));
            Assert.That(mailbox.Sync.Projects.Mails.Select(mail => mail.Flags), Is.EqualTo(new[] { @"\Seen", @"\Flagged \Seen" }));
            await mailbox.AssertIndexFitsAsync(mailbox.Sync.Inbox, mailbox.Sync.Projects);
        }
    }

    [Test]
    public async Task MovingTakesAMailOutOfOneFolderOnly()
    {
        await using var mailbox = await ChangeableMailbox.CreateAsync();
        var archive = mailbox.Sync.Mailbox.AddFolder("Archiv");
        mailbox.Sync.Projects.Add("offer");
        archive.Add("report");
        await mailbox.SyncAsync();

        var fromInbox = await mailbox.ChangeAsync(MailChangeAction.MoveTo("Archiv"), await mailbox.FindMailsAsync("offer"));
        var fromInboxOnly = await mailbox.ChangeAsync(TO_PROJECTS, await mailbox.FindMailsAsync("report", "schedule"), ["Archiv"]);
        using (Assert.EnterMultipleScope())
        {
            Assert.That(fromInbox.Count(MailChangeResult.CHANGED), Is.EqualTo(1));
            Assert.That(fromInbox.ElsewhereCount, Is.EqualTo(1));
            Assert.That(fromInboxOnly.Count(MailChangeResult.CHANGED), Is.EqualTo(1));
            Assert.That(fromInboxOnly.Count(MailChangeResult.ALREADY_DONE), Is.EqualTo(1), "It lies in the target already, and in none of the folders it was picked from.");
            Assert.That(mailbox.Sync.Inbox.Mails.Select(mail => mail.Name), Is.EqualTo(new[] { "report" }));
            Assert.That(archive.Mails.Select(mail => mail.Name), Is.EqualTo(new[] { "offer" }));
            Assert.That(mailbox.Sync.Projects.Mails.Select(mail => mail.Name), Is.EqualTo(new[] { "schedule", "offer", "report" }));
            await mailbox.AssertIndexFitsAsync(mailbox.Sync.Inbox, archive, mailbox.Sync.Projects);
        }
    }

    [Test]
    public async Task WhatLiesOutsideTheRootFolderStays()
    {
        await using var mailbox = await ChangeableMailbox.CreateAsync();
        var sent = mailbox.Sync.Mailbox.AddFolder("Gesendet", @"\HasNoChildren \Sent");
        sent.Add("answer", string.Empty);
        await mailbox.SyncAsync();
        mailbox.Configure(settings => settings with { RootFolder = "INBOX" });

        var mailIds = await mailbox.FindMailsAsync("answer");
        var preview = await mailbox.PreviewAsync(MailChangeAction.Mark(true, null), mailIds);
        var marked = await mailbox.ChangeAsync(MailChangeAction.Mark(true, null), mailIds);
        var moved = await mailbox.ChangeAsync(MailChangeAction.MoveTo("Gesendet"), await mailbox.FindMailsAsync("offer"));
        using (Assert.EnterMultipleScope())
        {
            Assert.That(preview.ChangeableMailIds, Is.Empty);
            Assert.That(preview.Count(MailChangeResult.OUTSIDE_ROOT), Is.EqualTo(1));
            Assert.That(marked.Count(MailChangeResult.OUTSIDE_ROOT), Is.EqualTo(1));
            Assert.That(sent.Mails.Single().Flags, Is.Empty);
            Assert.That(moved.Status, Is.EqualTo(MailboxChangeStatus.TARGET_NOT_AVAILABLE));
            Assert.That(mailbox.Sync.Inbox.Mails, Has.Count.EqualTo(2));
        }
    }

    [TestCase("Papierkorb", @"\HasNoChildren \Trash")]
    [TestCase("Alle", @"\HasNoChildren \All")]
    [TestCase("Unbekannt", null)]
    public async Task OnlyAFolderToSortMailsIntoIsATarget(string folderPath, string? attributes)
    {
        await using var mailbox = await ChangeableMailbox.CreateAsync();
        if (attributes is not null)
            mailbox.Sync.Mailbox.AddFolder(folderPath, attributes);

        await mailbox.SyncAsync();
        var mailIds = await mailbox.FindMailsAsync("offer");
        var preview = await mailbox.PreviewAsync(MailChangeAction.MoveTo(folderPath), mailIds);
        var outcome = await mailbox.ChangeAsync(MailChangeAction.MoveTo(folderPath), mailIds);
        using (Assert.EnterMultipleScope())
        {
            Assert.That(preview.IsTargetAvailable, Is.False);
            Assert.That(outcome.Status, Is.EqualTo(MailboxChangeStatus.TARGET_NOT_AVAILABLE));
            Assert.That(mailbox.Sync.Inbox.Mails, Has.Count.EqualTo(2));
        }
    }

    /// <remarks>
    /// The user deleted the folder in a mail program, which moved it into the trash, and the index of an earlier version of AI Studio still knows it there.
    /// </remarks>
    [Test]
    public async Task AFolderInsideTheTrashIsNoTargetEvenWhenTheIndexKnowsIt()
    {
        await using var mailbox = await ChangeableMailbox.CreateAsync();
        var unmarkedTrash = mailbox.Sync.Mailbox.AddFolder("Papierkorb");
        mailbox.Sync.Mailbox.AddFolder("Papierkorb/Alt");
        await mailbox.SyncAsync();
        mailbox.Sync.Mailbox.DeleteFolder(unmarkedTrash);
        mailbox.Sync.Mailbox.AddFolder("Papierkorb", @"\HasChildren \Trash");

        var outcome = await mailbox.ChangeAsync(MailChangeAction.MoveTo("Papierkorb/Alt"), await mailbox.FindMailsAsync("offer"));
        using (Assert.EnterMultipleScope())
        {
            Assert.That((await mailbox.Sync.GetStoredFoldersAsync()).Select(folder => folder.Path), Does.Contain("Papierkorb/Alt"));
            Assert.That(outcome.Status, Is.EqualTo(MailboxChangeStatus.TARGET_NOT_AVAILABLE));
            Assert.That(mailbox.Sync.Inbox.Mails, Has.Count.EqualTo(2));
        }
    }

    /// <remarks>
    /// At Gmail, a mail out of the inbox still lies in the folder which holds all mails.
    /// </remarks>
    [Test]
    public async Task AMailWhichStaysInTheFolderForAllMailsCountsAsMoved()
    {
        await using var mailbox = await ChangeableMailbox.CreateAsync();
        var allMails = mailbox.Sync.Mailbox.AddFolder("Alle", @"\HasNoChildren \All");
        allMails.KeepsMovedMails = true;
        allMails.Add("archived");
        await mailbox.SyncAsync();

        var outcome = await mailbox.ChangeAsync(TO_PROJECTS, await mailbox.FindMailsAsync("archived"));
        using (Assert.EnterMultipleScope())
        {
            Assert.That(outcome.Count(MailChangeResult.CHANGED), Is.EqualTo(1));
            Assert.That(outcome.ElsewhereCount, Is.Zero);
            await mailbox.AssertIndexFitsAsync(allMails, mailbox.Sync.Projects);
        }
    }

    [Test]
    public async Task TheServerKnowsBetterThanTheIndex()
    {
        await using var mailbox = await ChangeableMailbox.CreateAsync(mailCount: 3);
        await mailbox.SyncAsync();
        var mailIds = await mailbox.GetMailIdsInAsync("INBOX");
        mailbox.Sync.Inbox.Remove("mail 0");
        mailbox.Sync.Inbox.SetFlags("mail 1", @"\Seen \Flagged");

        var outcome = await mailbox.ChangeAsync(MailChangeAction.Mark(true, null), [..mailIds, "an unknown mail"]);
        using (Assert.EnterMultipleScope())
        {
            Assert.That(outcome.Count(MailChangeResult.CHANGED), Is.EqualTo(1));
            Assert.That(outcome.Count(MailChangeResult.ALREADY_DONE), Is.EqualTo(3));
            Assert.That(outcome.Count(MailChangeResult.NOT_FOUND), Is.EqualTo(2));
            Assert.That(outcome.IsSyncRequested, Is.True);
            Assert.That(mailbox.Sync.Server.Commands.Where(command => command.StartsWith("UID STORE", StringComparison.Ordinal)), Is.EqualTo(new[] { @"UID STORE 5 +FLAGS.SILENT (\Seen)" }), "The mail which is read already is left out.");
        }
    }

    [Test]
    public async Task AFolderWhichWasNumberedAnewWaitsForTheNextSync([Values] bool isTarget)
    {
        await using var mailbox = await ChangeableMailbox.CreateAsync(mailCount: 3);
        await mailbox.SyncAsync();
        var mailIds = await mailbox.GetMailIdsInAsync("INBOX");
        (isTarget ? mailbox.Sync.Projects : mailbox.Sync.Inbox).UidValidity++;

        var outcome = await mailbox.ChangeAsync(TO_PROJECTS, mailIds);
        using (Assert.EnterMultipleScope())
        {
            Assert.That(outcome.Count(MailChangeResult.INDEX_OUTDATED), Is.EqualTo(5));
            Assert.That(outcome.IsSyncRequested, Is.True);
            Assert.That(outcome.ChangeId, Is.Null);
            Assert.That(mailbox.Sync.Inbox.Mails, Has.Count.EqualTo(5));
        }
    }

    [Test]
    public async Task AFolderWhichKeepsNoFlagsStaysAsItIs()
    {
        await using var mailbox = await ChangeableMailbox.CreateAsync(mailCount: 1);
        mailbox.Sync.Inbox.PermanentFlags = @"\Seen";
        mailbox.Sync.Projects.IsReadOnly = true;
        await mailbox.SyncAsync();

        var flagged = await mailbox.ChangeAsync(MailChangeAction.Mark(null, true), await mailbox.FindMailsAsync("mail 0"));
        var moved = await mailbox.ChangeAsync(MailChangeAction.MoveTo("INBOX"), await mailbox.FindMailsAsync("schedule"));
        var read = await mailbox.ChangeAsync(MailChangeAction.Mark(true, null), await mailbox.FindMailsAsync("mail 0"));
        using (Assert.EnterMultipleScope())
        {
            Assert.That(flagged.Count(MailChangeResult.FOLDER_READ_ONLY), Is.EqualTo(1));
            Assert.That(moved.Count(MailChangeResult.FOLDER_READ_ONLY), Is.EqualTo(1));
            Assert.That(read.Count(MailChangeResult.CHANGED), Is.EqualTo(1));
            await mailbox.AssertIndexFitsAsync(mailbox.Sync.Inbox, mailbox.Sync.Projects);
        }
    }

    [Test]
    public async Task ALongChangeGivesTheConnectionBackInBetween()
    {
        await using var mailbox = await ChangeableMailbox.CreateAsync(mailCount: 200, changeShare: TimeSpan.Zero);
        await mailbox.SyncAsync();
        var progress = new List<MailboxChangeProgress>();
        var outcome = await mailbox.ChangeAsync(TO_PROJECTS, await mailbox.GetMailIdsInAsync("INBOX"), reportProgress: progress.Add);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(outcome.Count(MailChangeResult.CHANGED), Is.EqualTo(202));
            Assert.That(mailbox.Access.Leases, Is.GreaterThanOrEqualTo(3));
            Assert.That(progress[0], Is.EqualTo(new MailboxChangeProgress(0, 202, true)));
            Assert.That(progress.Where(step => !step.IsWaiting).Select(step => step.DoneCount).Distinct(), Is.EqualTo(new[] { 0, 90, 180, 202 }));
            await mailbox.AssertIndexFitsAsync(mailbox.Sync.Inbox, mailbox.Sync.Projects);
        }
    }

    [Test]
    public async Task StoppingEndsAChangeAfterTheCurrentBatch()
    {
        await using var mailbox = await ChangeableMailbox.CreateAsync(mailCount: 200);
        await mailbox.SyncAsync();
        var stopSource = new CancellationTokenSource();
        mailbox.Sync.Mailbox.BeforeChange = _ => stopSource.Cancel();
        var outcome = await mailbox.ChangeAsync(TO_PROJECTS, await mailbox.GetMailIdsInAsync("INBOX"), stopToken: stopSource.Token);
        var overview = (await mailbox.Journal.GetMailboxChangesAsync(mailbox.ChatId, TOKEN)).Single();

        using (Assert.EnterMultipleScope())
        {
            Assert.That(outcome.Status, Is.EqualTo(MailboxChangeStatus.STOPPED));
            Assert.That(outcome.Count(MailChangeResult.CHANGED), Is.EqualTo(90));
            Assert.That(outcome.Count(MailChangeResult.NOT_REACHED), Is.EqualTo(112));
            Assert.That(overview.Change.Id, Is.EqualTo(outcome.ChangeId));
            Assert.That(overview.UndoableCount, Is.EqualTo(90));
            await mailbox.AssertIndexFitsAsync(mailbox.Sync.Inbox, mailbox.Sync.Projects);
            await mailbox.AssertSyncFindsNothingAsync();
        }
    }

    [Test]
    public async Task AStopBeforeItsTurnLeavesEveryMail()
    {
        await using var mailbox = await ChangeableMailbox.CreateAsync(mailCount: 1);
        await mailbox.SyncAsync();
        using var stopSource = new CancellationTokenSource();
        await stopSource.CancelAsync();

        var outcome = await mailbox.ChangeAsync(TO_PROJECTS, await mailbox.GetMailIdsInAsync("INBOX"), stopToken: stopSource.Token);
        using (Assert.EnterMultipleScope())
        {
            Assert.That(outcome.Status, Is.EqualTo(MailboxChangeStatus.STOPPED));
            Assert.That(outcome.Count(MailChangeResult.NOT_REACHED), Is.EqualTo(3));
            Assert.That(mailbox.Sync.Inbox.Mails, Has.Count.EqualTo(3));
        }
    }

    /// <remarks>
    /// Whether the command arrived or not: no mail moves twice, none stays behind, and none lies in both folders.
    /// </remarks>
    [Test]
    public async Task AConnectionWhichBreaksOnceDoesNoHarm(
        [Values(ChangeableMailbox.WITH_MOVE, ChangeableMailbox.WITHOUT_MOVE)] string capabilities,
        [Values("UID MOVE", "UID COPY", "UID STORE", "UID EXPUNGE")] string brokenCommand,
        [Values] bool wasCarriedOut)
    {
        await using var mailbox = await ChangeableMailbox.CreateAsync(capabilities, 100);
        await mailbox.SyncAsync();
        var hasBroken = false;
        if (wasCarriedOut)
            mailbox.Sync.Mailbox.AfterChange = BreakOnce;
        else
            mailbox.Sync.Mailbox.BeforeChange = BreakOnce;

        var signIns = mailbox.Sync.SignIns;
        var outcome = await mailbox.ChangeAsync(TO_PROJECTS, await mailbox.GetMailIdsInAsync("INBOX"));
        var overview = (await mailbox.Journal.GetMailboxChangesAsync(mailbox.ChatId, TOKEN)).Single();
        using (Assert.EnterMultipleScope())
        {
            Assert.That(hasBroken, Is.EqualTo(capabilities == ChangeableMailbox.WITH_MOVE == (brokenCommand is "UID MOVE")));
            Assert.That(mailbox.Sync.SignIns - signIns, Is.EqualTo(hasBroken ? 2 : 1));
            Assert.That(outcome.Status, Is.EqualTo(MailboxChangeStatus.DONE));
            Assert.That(outcome.Count(MailChangeResult.CHANGED), Is.EqualTo(102));
            Assert.That(mailbox.Sync.Inbox.Mails, Is.Empty);
            Assert.That(mailbox.Sync.Projects.Mails.Select(mail => mail.Name), Is.Unique);
            Assert.That(mailbox.Sync.Projects.Mails, Has.Count.EqualTo(103));
            Assert.That(overview.Count(MailChangeState.CHANGED), Is.EqualTo(102));
            Assert.That(overview.Count(MailChangeState.PENDING), Is.Zero);
            await mailbox.AssertIndexFitsAsync(mailbox.Sync.Inbox, mailbox.Sync.Projects);
            await mailbox.AssertSyncFindsNothingAsync();
        }

        return;

        void BreakOnce(string command)
        {
            if (hasBroken || !command.StartsWith(brokenCommand, StringComparison.Ordinal))
                return;

            hasBroken = true;
            throw new IOException("The connection broke.");
        }
    }

    [Test]
    public async Task AConnectionWhichBreaksAgainEndsTheChangeAndLeavesANote()
    {
        await using var mailbox = await ChangeableMailbox.CreateAsync(mailCount: 100);
        await mailbox.SyncAsync();
        mailbox.Sync.Mailbox.BeforeChange = _ => throw new IOException("The connection broke.");
        var outcome = await mailbox.ChangeAsync(TO_PROJECTS, await mailbox.GetMailIdsInAsync("INBOX"));
        var overview = (await mailbox.Journal.GetMailboxChangesAsync(mailbox.ChatId, TOKEN)).Single();

        using (Assert.EnterMultipleScope())
        {
            Assert.That(outcome.Status, Is.EqualTo(MailboxChangeStatus.CONNECTION_FAILED));
            Assert.That(outcome.Count(MailChangeResult.UNCERTAIN), Is.EqualTo(90));
            Assert.That(outcome.Count(MailChangeResult.NOT_REACHED), Is.EqualTo(12));
            Assert.That(overview.Count(MailChangeState.PENDING), Is.EqualTo(90));
            Assert.That(overview.Count(MailChangeState.NOT_CHANGED), Is.EqualTo(90), "After the first time, it turned out that nothing had arrived.");
        }
    }

    [Test]
    public async Task AServerWhichCannotRemoveCopiedMailsLeavesThemInBothFolders()
    {
        await using var mailbox = await ChangeableMailbox.CreateAsync(ChangeableMailbox.WITHOUT_MOVE, 100);
        await mailbox.SyncAsync();
        mailbox.Sync.Inbox.RefusesExpunge = true;
        var outcome = await mailbox.ChangeAsync(TO_PROJECTS, await mailbox.GetMailIdsInAsync("INBOX"));

        using (Assert.EnterMultipleScope())
        {
            Assert.That(outcome.Status, Is.EqualTo(MailboxChangeStatus.SERVER_REFUSED));
            Assert.That(outcome.Count(MailChangeResult.COPIED_ONLY), Is.EqualTo(90));
            Assert.That(outcome.Count(MailChangeResult.NOT_REACHED), Is.EqualTo(12));
            Assert.That(outcome.IsSyncRequested, Is.True);
            Assert.That(mailbox.Sync.Inbox.Mails.Select(mail => mail.Flags), Has.None.Contains(@"\Deleted"), "Or another mail program would remove them one day.");
        }

        await mailbox.SyncAsync();
        await mailbox.AssertIndexFitsAsync(mailbox.Sync.Inbox, mailbox.Sync.Projects);
    }

    /// <remarks>
    /// Only their flags keep these mails in the index, which reaches back twelve months.
    /// </remarks>
    [Test]
    public async Task AnOldMailLeavesTheIndexTogetherWithItsFlag()
    {
        await using var mailbox = await ChangeableMailbox.CreateAsync(mailCount: 3);
        mailbox.Configure(settings => settings with { MaxAge = MailboxMaxAge.LAST_12_MONTHS });
        mailbox.Sync.Inbox.Add("old contract", @"\Seen \Flagged", new DateTimeOffset(2020, 1, 2, 9, 0, 0, TimeSpan.Zero));
        mailbox.Sync.Inbox.Add("recent contract", @"\Seen \Flagged", DateTimeOffset.UtcNow.AddDays(-1));
        await mailbox.SyncAsync();

        var mailIds = await mailbox.FindMailsAsync("old contract", "recent contract");
        var preview = await mailbox.PreviewAsync(MailChangeAction.Mark(null, false), mailIds);
        var outcome = await mailbox.ChangeAsync(MailChangeAction.Mark(null, false), mailIds);
        var placesAfterChange = await mailbox.Sync.Store.Client.GetMailPlacesAsync(MailboxSync.MAILBOX_ID, mailIds, TOKEN);
        using (Assert.EnterMultipleScope())
        {
            Assert.That(preview.ChangeableMailIds, Is.EqualTo(mailIds));
            Assert.That(preview.LeavingIndexCount, Is.EqualTo(1));
            Assert.That(outcome.Count(MailChangeResult.CHANGED), Is.EqualTo(2));
            Assert.That(outcome.LeftIndexCount, Is.EqualTo(1));
            Assert.That(placesAfterChange.Select(mail => mail.MailId), Is.EqualTo(new[] { mailIds[1] }));
            await mailbox.AssertSyncFindsNothingAsync();
        }
    }

    [Test]
    public async Task WithoutAJournalNothingChanges()
    {
        await using var mailbox = await ChangeableMailbox.CreateAsync(mailCount: 1);
        await mailbox.SyncAsync();
        mailbox.HasJournal = false;
        var outcome = await mailbox.ChangeAsync(TO_PROJECTS, await mailbox.GetMailIdsInAsync("INBOX"));

        using (Assert.EnterMultipleScope())
        {
            Assert.That(outcome.Status, Is.EqualTo(MailboxChangeStatus.NOT_UNDOABLE));
            Assert.That(mailbox.Access.Leases, Is.Zero);
            Assert.That(mailbox.Sync.Inbox.Mails, Has.Count.EqualTo(3));
        }
    }

    /// <remarks>
    /// Such a server tells no modification sequences, so the next sync compares the flags of every mail.
    /// </remarks>
    [Test]
    public async Task AServerWithoutModificationSequencesTakesChangesAsWell()
    {
        await using var mailbox = await ChangeableMailbox.CreateAsync("IMAP4rev1 SASL-IR AUTH=PLAIN NAMESPACE UNSELECT MOVE UIDPLUS", 120);
        await mailbox.SyncAsync();
        var mailIds = await mailbox.GetMailIdsInAsync("INBOX");
        var marked = await mailbox.ChangeAsync(MailChangeAction.Mark(true, true), mailIds);
        var moved = await mailbox.ChangeAsync(TO_PROJECTS, mailIds);
        using (Assert.EnterMultipleScope())
        {
            Assert.That(marked.Count(MailChangeResult.CHANGED), Is.EqualTo(122));
            Assert.That(moved.Count(MailChangeResult.CHANGED), Is.EqualTo(122));
            await mailbox.AssertIndexFitsAsync(mailbox.Sync.Inbox, mailbox.Sync.Projects);
            await mailbox.AssertSyncFindsNothingAsync();
        }
    }

    [Test]
    public async Task TheFolderCountsFollowButWhatTheNextSyncComparesStays()
    {
        await using var mailbox = await ChangeableMailbox.CreateAsync(mailCount: 3);
        await mailbox.SyncAsync();
        var before = await mailbox.Sync.GetStoredFoldersAsync();
        await mailbox.ChangeAsync(TO_PROJECTS, await mailbox.GetMailIdsInAsync("INBOX"));
        var after = await mailbox.Sync.GetStoredFoldersAsync();

        Assert.That(after, Is.EqualTo(new[]
        {
            before[0] with { ServerMessageCount = 0, ServerUnseenCount = 0 },
            before[1] with { ServerMessageCount = 6, ServerUnseenCount = 3 },
        }));
    }

    [Test]
    public async Task TheLogNamesNoFolderAndNoMail()
    {
        await using var mailbox = await ChangeableMailbox.CreateAsync(ChangeableMailbox.WITHOUT_MOVE, 2);
        await mailbox.SyncAsync();
        mailbox.Sync.Inbox.RefusesExpunge = true;
        await mailbox.ChangeAsync(TO_PROJECTS, await mailbox.GetMailIdsInAsync("INBOX"));

        var log = string.Join('\n', mailbox.Log.Entries.Select(entry => entry.Message));
        using (Assert.EnterMultipleScope())
        {
            Assert.That(log, Does.Contain(MailboxSync.MAILBOX_ID));
            Assert.That(log, Does.Not.Contain(PROJECTS).And.Not.Contain("INBOX").And.Not.Contain("offer").And.Not.Contain("example.org"));
        }
    }
}