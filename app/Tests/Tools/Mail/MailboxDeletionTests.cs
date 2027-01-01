using AIStudio.Tools.Databases.ProvenanceStore;
using AIStudio.Tools.Mail;
using AIStudio.Tools.Services.MailboxChanges;

namespace AIStudio.Tests.Tools.Mail;

/// <summary>
/// Checks that the mails the AI deletes end up in the folder for deleted mails, that nobody finds them anymore, and that the user gets them back.
/// </summary>
/// <remarks>
/// The scripted server knows no command which removes mails nobody named, nor one which removes a folder. A
/// test fails when AI Studio sends one.
/// </remarks>
[TestFixture]
public sealed class MailboxDeletionTests
{
    private const string TRASH = "Papierkorb";

    private static readonly CancellationToken TOKEN = CancellationToken.None;

    private static readonly MailChangeAction DELETE = MailChangeAction.Delete();

    [Test]
    public async Task DeletedMailsGoIntoAFolderOfTheirOwnAndComeBack([Values(ChangeableMailbox.WITH_MOVE, ChangeableMailbox.WITHOUT_MOVE)] string capabilities, [Values] bool tellsNewUids, [Values] bool wasSyncedSince)
    {
        await using var mailbox = await ChangeableMailbox.CreateAsync(capabilities, 200);
        await mailbox.SyncAsync();
        mailbox.Sync.Mailbox.TellsNewUids = tellsNewUids || capabilities == ChangeableMailbox.WITHOUT_MOVE;

        var mailsBefore = mailbox.Sync.Inbox.Mails.Select(mail => $"{mail.Name}, {mail.Flags}").ToList();
        var mailIds = await mailbox.GetMailIdsInAsync("INBOX");
        var preview = await mailbox.PreviewAsync(DELETE, mailIds);
        var deleted = await mailbox.ChangeAsync(DELETE, mailIds);
        var deletion = (await mailbox.GetOverviewAsync(deleted)).Change;
        using (Assert.EnterMultipleScope())
        {
            Assert.That(preview.ChangeableMailIds, Is.EqualTo(mailIds));
            Assert.That(deleted.Status, Is.EqualTo(MailboxChangeStatus.DONE));
            Assert.That(deleted.Count(MailChangeResult.CHANGED), Is.EqualTo(202));
            Assert.That(deleted.ElsewhereCount, Is.Zero);
            Assert.That(deleted.IsSyncRequested, Is.False);
            Assert.That(mailbox.Sync.Inbox.Mails, Is.Empty);
            Assert.That(mailbox.DeletedMails.Mails.Select(mail => $"{mail.Name}, {mail.Flags}"), Is.EqualTo(mailsBefore));
            Assert.That(mailbox.Sync.Mailbox.SubscribedFolders, Is.EqualTo(new[] { MailDeletionFolder.DEFAULT_NAME }));
            Assert.That(deletion.Action, Is.EqualTo(MailChangeAction.DeleteInto(MailDeletionFolder.DEFAULT_NAME)));
            Assert.That(await mailbox.GetMailIdsInAsync("INBOX"), Is.Empty, "The AI finds the mails no longer.");
            await mailbox.AssertIndexFitsAsync(mailbox.Sync.Inbox, mailbox.Sync.Projects);
        }

        if (wasSyncedSince)
            await mailbox.AssertSyncFindsNothingAsync();

        var undoPreview = await mailbox.Service.PreviewUndoAsync(deletion, TOKEN);
        var undone = await mailbox.UndoAsync(deleted);
        using (Assert.EnterMultipleScope())
        {
            Assert.That(undoPreview, Is.EqualTo(new MailboxUndoPreview(202, 0, 0)));
            Assert.That(undone.Status, Is.EqualTo(MailboxChangeStatus.DONE));
            Assert.That(undone.Count(MailChangeResult.CHANGED), Is.EqualTo(202));
            Assert.That(undone.IsSyncRequested, Is.False);
            Assert.That(mailbox.Sync.Inbox.Mails.Select(mail => $"{mail.Name}, {mail.Flags}"), Is.EqualTo(mailsBefore));
            Assert.That(mailbox.DeletedMails.Mails, Is.Empty);
            Assert.That((await mailbox.GetOverviewAsync(deleted)).Count(MailChangeState.UNDONE), Is.EqualTo(202));
            Assert.That((await mailbox.Sync.GetStoredFoldersAsync()).Select(folder => folder.Path), Does.Not.Contain(MailDeletionFolder.DEFAULT_NAME));
            await mailbox.AssertIndexFitsAsync(mailbox.Sync.Inbox, mailbox.Sync.Projects);
            await mailbox.AssertSyncFindsNothingAsync();
        }
    }

    [TestCase(null, ExpectedResult = "deleted: offer, offer; elsewhere: 0")]
    [TestCase("INBOX", ExpectedResult = "deleted: offer; elsewhere: 1")]
    public async Task<string> AMailInTwoFoldersLeavesThoseItWasPickedFrom(string? sourceFolderPath)
    {
        await using var mailbox = await ChangeableMailbox.CreateAsync();
        mailbox.Sync.Projects.Add("offer");
        await mailbox.SyncAsync();

        var deleted = await mailbox.ChangeAsync(DELETE, await mailbox.FindMailsAsync("offer"), sourceFolderPath is null ? null : [sourceFolderPath]);
        var names = string.Join(", ", mailbox.DeletedMails.Mails.Select(mail => mail.Name));
        await mailbox.AssertIndexFitsAsync(mailbox.Sync.Inbox, mailbox.Sync.Projects);

        await mailbox.UndoAsync(deleted);
        using (Assert.EnterMultipleScope())
        {
            Assert.That(mailbox.Sync.Inbox.Mails.Select(mail => mail.Name), Is.EquivalentTo(new[] { "offer", "report" }));
            Assert.That(mailbox.Sync.Projects.Mails.Select(mail => mail.Name), Is.EquivalentTo(new[] { "offer", "schedule" }));
            await mailbox.AssertIndexFitsAsync(mailbox.Sync.Inbox, mailbox.Sync.Projects);
        }

        return $"deleted: {names}; elsewhere: {deleted.ElsewhereCount}";
    }

    /// <remarks>
    /// As at Gmail, which takes a mail out of every folder once it goes into the trash.
    /// </remarks>
    [Test]
    public async Task AMailWhichVanishesFromItsOtherFoldersAlsoLeavesTheIndex([Values] bool wasPickedFromInbox)
    {
        await using var mailbox = await ChangeableMailbox.CreateAsync();
        var allMails = mailbox.Sync.Mailbox.AddFolder("Alle Nachrichten", @"\HasNoChildren \All");
        var trash = mailbox.Sync.Mailbox.AddFolder(TRASH, @"\HasNoChildren \Trash");
        var projects = mailbox.Sync.Projects;
        projects.Add("offer");
        foreach (var name in new[] { "offer", "report", "schedule" })
            allMails.Add(name);

        mailbox.Configure(settings => settings with { DeletionFolder = TRASH });
        await mailbox.SyncAsync();
        mailbox.Sync.Mailbox.AfterChange = _ =>
        {
            projects.Remove("offer");
            allMails.Remove("offer");
        };

        var deleted = await mailbox.ChangeAsync(DELETE, await mailbox.FindMailsAsync("offer"), wasPickedFromInbox ? ["INBOX"] : null);
        using (Assert.EnterMultipleScope())
        {
            Assert.That(deleted.Count(MailChangeResult.CHANGED), Is.EqualTo(1));
            Assert.That(deleted.ElsewhereCount, Is.Zero);
            Assert.That(deleted.IsSyncRequested, Is.False);
            Assert.That(trash.Mails.Select(mail => mail.Name), Is.EqualTo(new[] { "offer" }));
            await mailbox.AssertIndexFitsAsync(mailbox.Sync.Inbox, projects, allMails);
        }
    }

    [Test]
    public async Task AMailWhichStaysInAnotherFolderIsCounted([Values] bool isOutsideRootFolder)
    {
        await using var mailbox = await ChangeableMailbox.CreateAsync();
        var sent = mailbox.Sync.Mailbox.AddFolder("Gesendet", @"\HasNoChildren \Sent");
        sent.Add("offer");
        sent.IsReadOnly = !isOutsideRootFolder;
        await mailbox.SyncAsync();
        if (isOutsideRootFolder)
            mailbox.Configure(settings => settings with { RootFolder = "INBOX" });

        var deleted = await mailbox.ChangeAsync(DELETE, await mailbox.FindMailsAsync("offer", "report"));
        using (Assert.EnterMultipleScope())
        {
            Assert.That(deleted.Count(MailChangeResult.CHANGED), Is.EqualTo(2));
            Assert.That(deleted.ElsewhereCount, Is.EqualTo(1));
            Assert.That(sent.Mails, Has.Count.EqualTo(1));
            Assert.That(mailbox.DeletedMails.Mails, Has.Count.EqualTo(2));
            await mailbox.AssertIndexFitsAsync(mailbox.Sync.Inbox, sent);
        }
    }

    [TestCase(null, @"\All", ExpectedResult = MailboxChangeStatus.DELETION_FOLDER_NOT_CHOSEN)]
    [TestCase("Projekte", @"\All", ExpectedResult = MailboxChangeStatus.DELETION_FOLDER_UNSUITABLE)]
    [TestCase(TRASH, @"\All", ExpectedResult = MailboxChangeStatus.DONE)]
    [TestCase(TRASH, @"\Archive", ExpectedResult = MailboxChangeStatus.DONE)]
    [TestCase("INBOX", @"\Archive", ExpectedResult = MailboxChangeStatus.DELETION_FOLDER_UNSUITABLE)]
    [TestCase("Gel&APY-scht", @"\Archive", ExpectedResult = MailboxChangeStatus.DELETION_FOLDER_MISSING)]
    public async Task<MailboxChangeStatus> OnlyASuitableFolderTakesDeletedMails(string? chosenFolder, string attribute)
    {
        await using var mailbox = await ChangeableMailbox.CreateAsync();
        mailbox.Sync.Mailbox.AddFolder(TRASH, @"\HasNoChildren \Trash");
        mailbox.Sync.Mailbox.AddFolder("Archiv", $@"\HasNoChildren {attribute}");
        await mailbox.SyncAsync();
        mailbox.Configure(settings => settings with { DeletionFolder = chosenFolder ?? string.Empty });

        var deleted = await mailbox.ChangeAsync(DELETE, await mailbox.FindMailsAsync("offer", "schedule"));
        var hasDeleted = deleted.Status is MailboxChangeStatus.DONE;
        using (Assert.EnterMultipleScope())
        {
            Assert.That(deleted.ChangeId, hasDeleted ? Is.Not.Null : Is.Null);
            Assert.That(deleted.Count(hasDeleted ? MailChangeResult.CHANGED : MailChangeResult.NOT_REACHED), Is.EqualTo(2));
            Assert.That(mailbox.Sync.Inbox.Mails, Has.Count.EqualTo(hasDeleted ? 1 : 2));
            Assert.That(mailbox.Sync.Mailbox.Folders, Has.Count.EqualTo(4), "A folder which the user has to choose is never created.");
            Assert.That(MailboxChangeTexts.DescribeFailure(deleted.Status), hasDeleted ? Is.Null : Does.Contain("folder"));
        }

        return deleted.Status;
    }

    [Test]
    public async Task AFolderCreatedInsideTheInboxIsUsedAgain()
    {
        await using var mailbox = await ChangeableMailbox.CreateAsync();
        var folder = mailbox.Sync.Mailbox.AddFolder($"INBOX/{MailDeletionFolder.DEFAULT_NAME}");
        await mailbox.SyncAsync();
        await mailbox.ChangeAsync(DELETE, await mailbox.FindMailsAsync("offer"));

        using (Assert.EnterMultipleScope())
        {
            Assert.That(folder.Mails.Select(mail => mail.Name), Is.EqualTo(new[] { "offer" }));
            Assert.That(mailbox.Sync.Mailbox.Folders, Has.Count.EqualTo(3));
        }
    }

    /// <remarks>
    /// An empty folder nobody asked for would only puzzle the user.
    /// </remarks>
    [Test]
    public async Task NoFolderIsCreatedWhenNothingCanBeDeleted([Values] bool movesMails)
    {
        await using var mailbox = await ChangeableMailbox.CreateAsync(movesMails ? ChangeableMailbox.WITH_MOVE : MailboxSync.CAPABILITIES);
        await mailbox.SyncAsync();
        var deleted = await mailbox.ChangeAsync(DELETE, movesMails ? ["a mail nobody knows"] : await mailbox.FindMailsAsync("offer"));

        using (Assert.EnterMultipleScope())
        {
            Assert.That(deleted.Status, Is.EqualTo(movesMails ? MailboxChangeStatus.DONE : MailboxChangeStatus.MOVING_NOT_SUPPORTED));
            Assert.That(deleted.Count(MailChangeResult.CHANGED), Is.Zero);
            Assert.That(mailbox.Sync.Mailbox.Folders, Has.Count.EqualTo(2));
        }
    }

    [Test]
    public async Task AServerWhichLetsNobodyCreateFoldersKeepsEveryMail()
    {
        await using var mailbox = await ChangeableMailbox.CreateAsync();
        await mailbox.SyncAsync();
        mailbox.Sync.Mailbox.RefusesNewFolders = true;
        var deleted = await mailbox.ChangeAsync(DELETE, await mailbox.FindMailsAsync("offer"));

        using (Assert.EnterMultipleScope())
        {
            Assert.That(deleted.Status, Is.EqualTo(MailboxChangeStatus.SERVER_REFUSED));
            Assert.That(deleted.ChangeId, Is.Null);
            Assert.That(mailbox.Sync.Inbox.Mails, Has.Count.EqualTo(2));
        }
    }

    /// <remarks>
    /// Whether the command arrived or not: no mail is deleted twice, none stays behind, and there is a single folder for them.
    /// </remarks>
    [Test]
    public async Task AConnectionWhichBreaksOnceDoesNoHarm(
        [Values(ChangeableMailbox.WITH_MOVE, ChangeableMailbox.WITHOUT_MOVE)] string capabilities,
        [Values("CREATE", "UID MOVE", "UID COPY", "UID STORE", "UID EXPUNGE")] string brokenCommand,
        [Values] bool wasCarriedOut)
    {
        await using var mailbox = await ChangeableMailbox.CreateAsync(capabilities, 100);
        await mailbox.SyncAsync();
        var hasBroken = false;
        if (wasCarriedOut)
            mailbox.Sync.Mailbox.AfterChange = BreakOnce;
        else
            mailbox.Sync.Mailbox.BeforeChange = BreakOnce;

        var deleted = await mailbox.ChangeAsync(DELETE, await mailbox.GetMailIdsInAsync("INBOX"));
        var overview = (await mailbox.Journal.GetMailboxChangesAsync(mailbox.ChatId, TOKEN)).Single();
        using (Assert.EnterMultipleScope())
        {
            Assert.That(hasBroken, Is.EqualTo(brokenCommand is "CREATE" || capabilities == ChangeableMailbox.WITH_MOVE == (brokenCommand is "UID MOVE")));
            Assert.That(deleted.Status, Is.EqualTo(MailboxChangeStatus.DONE));
            Assert.That(deleted.Count(MailChangeResult.CHANGED), Is.EqualTo(102));
            Assert.That(deleted.ElsewhereCount, Is.Zero);
            Assert.That(mailbox.Sync.Inbox.Mails, Is.Empty);
            Assert.That(mailbox.DeletedMails.Mails.Select(mail => mail.Name), Is.Unique);
            Assert.That(mailbox.DeletedMails.Mails, Has.Count.EqualTo(102));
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

    /// <remarks>
    /// As after a crash: the journal says that a batch was about to be deleted, and nobody has looked since.
    /// </remarks>
    [Test]
    public async Task ABatchNobodyLookedAfterComesBack([Values("UID MOVE", "UID COPY", "UID EXPUNGE")] string lastCommand, [Values] bool wasCarriedOut, [Values] bool wasSyncedSince)
    {
        await using var mailbox = await ChangeableMailbox.CreateAsync(lastCommand is "UID MOVE" ? ChangeableMailbox.WITH_MOVE : ChangeableMailbox.WITHOUT_MOVE, 100);
        await mailbox.SyncAsync();
        var namesBefore = mailbox.Sync.Inbox.Mails.Select(mail => mail.Name).ToList();
        var server = mailbox.Sync.Mailbox;
        if (wasCarriedOut)
            server.AfterChange = Break;
        else
            server.BeforeChange = Break;

        var deleted = await mailbox.ChangeAsync(DELETE, await mailbox.GetMailIdsInAsync("INBOX"));
        server.AfterChange = null;
        server.BeforeChange = null;
        server.RefusesConnections = false;
        if (wasSyncedSince)
            await mailbox.SyncAsync();

        var undone = await mailbox.UndoAsync(deleted);
        using (Assert.EnterMultipleScope())
        {
            Assert.That(deleted.Status, Is.EqualTo(MailboxChangeStatus.CONNECTION_FAILED));
            Assert.That(deleted.Count(MailChangeResult.UNCERTAIN), Is.EqualTo(90));
            Assert.That(undone.Status, Is.EqualTo(MailboxChangeStatus.DONE));
            Assert.That(undone.ElsewhereCount, Is.Zero);
            Assert.That((await mailbox.GetOverviewAsync(deleted)).UndoableCount, Is.Zero);
            Assert.That(mailbox.Sync.Inbox.Mails.Select(mail => mail.Name), Is.EquivalentTo(namesBefore));
            Assert.That(mailbox.Sync.Inbox.Mails.Select(mail => mail.Flags), Has.None.Contains(@"\Deleted"));
        }

        await mailbox.SyncAsync();
        await mailbox.AssertIndexFitsAsync(mailbox.Sync.Inbox, mailbox.Sync.Projects);
        return;

        void Break(string command)
        {
            if (!command.StartsWith(lastCommand, StringComparison.Ordinal))
                return;

            server.RefusesConnections = true;
            throw new IOException("The connection broke.");
        }
    }

    /// <remarks>
    /// No mail may come back twice.
    /// </remarks>
    [Test]
    public async Task UndoingWhichBrokeOffGoesOnTheNextTime([Values(ChangeableMailbox.WITH_MOVE, ChangeableMailbox.WITHOUT_MOVE)] string capabilities, [Values] bool wasCarriedOut)
    {
        await using var mailbox = await ChangeableMailbox.CreateAsync(capabilities, 100);
        await mailbox.SyncAsync();
        var namesBefore = mailbox.Sync.Inbox.Mails.Select(mail => mail.Name).ToList();
        var deleted = await mailbox.ChangeAsync(DELETE, await mailbox.GetMailIdsInAsync("INBOX"));
        var server = mailbox.Sync.Mailbox;
        if (wasCarriedOut)
            server.AfterChange = Break;
        else
            server.BeforeChange = Break;

        var firstAttempt = await mailbox.UndoAsync(deleted);
        server.AfterChange = null;
        server.BeforeChange = null;
        server.RefusesConnections = false;
        var secondAttempt = await mailbox.UndoAsync(deleted);
        using (Assert.EnterMultipleScope())
        {
            Assert.That(firstAttempt.Status, Is.EqualTo(MailboxChangeStatus.CONNECTION_FAILED));
            Assert.That(secondAttempt.Status, Is.EqualTo(MailboxChangeStatus.DONE));
            Assert.That(secondAttempt.Count(MailChangeResult.CHANGED), Is.EqualTo(102));
            Assert.That(mailbox.Sync.Inbox.Mails.Select(mail => mail.Name), Is.EquivalentTo(namesBefore));
            Assert.That(mailbox.DeletedMails.Mails, Is.Empty);
            await mailbox.AssertIndexFitsAsync(mailbox.Sync.Inbox, mailbox.Sync.Projects);
            await mailbox.AssertSyncFindsNothingAsync();
        }

        return;

        void Break(string command)
        {
            server.RefusesConnections = true;
            throw new IOException("The connection broke.");
        }
    }

    /// <remarks>
    /// The journal names the folder, so the settings may change afterward. The former folder is then one like any other, and the index knows it.
    /// </remarks>
    [Test]
    public async Task UndoingFindsTheMailsAfterAnotherFolderWasChosen([Values] bool wasSyncedSince)
    {
        await using var mailbox = await ChangeableMailbox.CreateAsync();
        var formerFolder = mailbox.Sync.Mailbox.AddFolder("Weg");
        mailbox.Configure(settings => settings with { DeletionFolder = "Weg" });
        await mailbox.SyncAsync();
        var deleted = await mailbox.ChangeAsync(DELETE, await mailbox.FindMailsAsync("offer", "schedule"));
        var deletedCount = formerFolder.Mails.Count;

        mailbox.Configure(settings => settings with { DeletionFolder = string.Empty });
        if (wasSyncedSince)
            await mailbox.SyncAsync();

        var undone = await mailbox.UndoAsync(deleted);
        using (Assert.EnterMultipleScope())
        {
            Assert.That(deletedCount, Is.EqualTo(2));
            Assert.That(undone.Count(MailChangeResult.CHANGED), Is.EqualTo(2));
            Assert.That(formerFolder.Mails, Is.Empty);
            Assert.That(mailbox.Sync.Inbox.Mails, Has.Count.EqualTo(2));
            Assert.That(mailbox.Sync.Projects.Mails, Has.Count.EqualTo(1));
            await mailbox.AssertIndexFitsAsync(mailbox.Sync.Inbox, mailbox.Sync.Projects);
            await mailbox.AssertSyncFindsNothingAsync();
        }
    }

    [Test]
    public async Task ADeletionKeepsToItsFolderWhenTheSettingsChangeMeanwhile()
    {
        await using var mailbox = await ChangeableMailbox.CreateAsync(mailCount: 200, changeShare: TimeSpan.Zero);
        var sync = mailbox.Sync;
        var otherFolder = sync.Mailbox.AddFolder("Weg");
        await mailbox.SyncAsync();
        sync.Mailbox.AfterChange = _ => sync.Configured = sync.Configured!.Value with { DeletionFolder = "Weg" };
        var deleted = await mailbox.ChangeAsync(DELETE, await mailbox.GetMailIdsInAsync("INBOX"));

        using (Assert.EnterMultipleScope())
        {
            Assert.That(mailbox.Access.Leases, Is.GreaterThanOrEqualTo(3));
            Assert.That(deleted.Count(MailChangeResult.CHANGED), Is.EqualTo(202));
            Assert.That(mailbox.DeletedMails.Mails, Has.Count.EqualTo(202));
            Assert.That(otherFolder.Mails, Is.Empty);
        }
    }

    [TestCase(false, ExpectedResult = MailChangeResult.NOT_FOUND)]
    [TestCase(true, ExpectedResult = MailChangeResult.FOLDER_MISSING)]
    public async Task<MailChangeResult> WhatSomebodyRemovedForGoodStaysGone(bool isFolderGone)
    {
        await using var mailbox = await ChangeableMailbox.CreateAsync();
        await mailbox.SyncAsync();
        var mailIds = await mailbox.FindMailsAsync("offer");
        var deleted = await mailbox.ChangeAsync(DELETE, mailIds);
        if (isFolderGone)
            mailbox.Sync.Mailbox.DeleteFolder(mailbox.DeletedMails);
        else
            mailbox.DeletedMails.Remove("offer");

        var undone = await mailbox.UndoAsync(deleted);
        Assert.That(mailbox.Sync.Inbox.Mails.Select(mail => mail.Name), Is.EqualTo(new[] { "report" }));
        return undone.Results[mailIds[0]];
    }

    [Test]
    public async Task NobodyMovesMailsIntoTheFolderForDeletedMails([Values(MailDeletionFolder.DEFAULT_NAME, "Weg")] string folderPath)
    {
        await using var mailbox = await ChangeableMailbox.CreateAsync();
        mailbox.Sync.Mailbox.AddFolder("Weg");
        await mailbox.SyncAsync();
        mailbox.Configure(settings => settings with { DeletionFolder = folderPath is "Weg" ? folderPath : string.Empty });
        await mailbox.ChangeAsync(DELETE, await mailbox.FindMailsAsync("offer"));
        var moved = await mailbox.ChangeAsync(MailChangeAction.MoveTo(folderPath), await mailbox.FindMailsAsync("report"));

        Assert.That(moved.Status, Is.EqualTo(MailboxChangeStatus.TARGET_NOT_AVAILABLE));
    }

    /// <remarks>
    /// Its index is a different one, and its next sync may be an hour away.
    /// </remarks>
    [Test]
    public async Task ADeletedMailIsGoneFromTheOtherMailboxOfTheAccountAsWell()
    {
        await using var mailbox = await ChangeableMailbox.CreateAsync();
        mailbox.Sync.Projects.Add("offer");
        await mailbox.SyncAsync();
        await mailbox.AddOtherMailboxAsync();

        var deleted = await mailbox.ChangeAsync(DELETE, await mailbox.FindMailsAsync("offer"));
        var syncsAfterDeleting = mailbox.Access.RequestedSyncIds.ToList();
        await mailbox.AssertOtherIndexFitsAsync(mailbox.Sync.Inbox, mailbox.Sync.Projects);

        await mailbox.UndoAsync(deleted);
        var syncsAfterUndoing = mailbox.Access.RequestedSyncIds.ToList();
        await mailbox.SyncOtherMailboxAsync();
        using (Assert.EnterMultipleScope())
        {
            Assert.That(syncsAfterDeleting, Is.EqualTo(new[] { ChangeableMailbox.OTHER_MAILBOX_ID }));
            Assert.That(syncsAfterUndoing, Is.EqualTo(new[] { ChangeableMailbox.OTHER_MAILBOX_ID, ChangeableMailbox.OTHER_MAILBOX_ID }));
            Assert.That(mailbox.Sync.EmbeddedTexts, Is.Empty);
            Assert.That(mailbox.Sync.Projects.Mails, Has.Count.EqualTo(2));
            await mailbox.AssertOtherIndexFitsAsync(mailbox.Sync.Inbox, mailbox.Sync.Projects);
        }
    }

    /// <remarks>
    /// There, the same UIDs stand for other mails.
    /// </remarks>
    [Test]
    public async Task AnOtherMailboxWhichKnowsTheFolderByItsOldNumbersIsLeftAlone()
    {
        await using var mailbox = await ChangeableMailbox.CreateAsync();
        await mailbox.AddOtherMailboxAsync();
        mailbox.Sync.Inbox.UidValidity++;
        await mailbox.SyncAsync();
        await mailbox.ChangeAsync(DELETE, await mailbox.FindMailsAsync("offer"));

        Assert.That(await mailbox.Sync.Store.Client.GetMailLocationsAsync(ChangeableMailbox.OTHER_MAILBOX_ID, "INBOX", TOKEN), Has.Count.EqualTo(2));
    }

    [Test]
    public async Task TheLogNamesNoFolderAndNoMail()
    {
        await using var mailbox = await ChangeableMailbox.CreateAsync(ChangeableMailbox.WITHOUT_MOVE, 2);
        await mailbox.SyncAsync();
        await mailbox.UndoAsync(await mailbox.ChangeAsync(DELETE, await mailbox.GetMailIdsInAsync("INBOX")));

        var log = string.Join('\n', mailbox.Log.Entries.Select(entry => entry.Message));
        using (Assert.EnterMultipleScope())
        {
            Assert.That(log, Does.Contain("IsDeletion=True"));
            Assert.That(log, Does.Not.Contain(MailDeletionFolder.DEFAULT_NAME).And.Not.Contain("INBOX").And.Not.Contain("offer").And.Not.Contain("example.org"));
        }
    }
}