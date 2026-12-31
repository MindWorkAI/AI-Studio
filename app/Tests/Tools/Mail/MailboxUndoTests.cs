using AIStudio.Settings.DataModel;
using AIStudio.Tools.Databases.ProvenanceStore;
using AIStudio.Tools.Services.MailboxChanges;

namespace AIStudio.Tests.Tools.Mail;

/// <summary>
/// Checks that the user can take back what AI Studio changed in a mailbox, and nothing else.
/// </summary>
/// <remarks>
/// This is why the AI may change mails at all without asking about every single one. Undoing has to work
/// after a crash, too, and it must never touch what somebody else did to the mails since.
/// </remarks>
[TestFixture]
public sealed class MailboxUndoTests
{
    private const string PROJECTS = "Projekte";

    private static readonly CancellationToken TOKEN = CancellationToken.None;

    private static readonly MailChangeAction TO_PROJECTS = MailChangeAction.MoveTo(PROJECTS);

    [Test]
    public async Task MovedMailsGoBack([Values(ChangeableMailbox.WITH_MOVE, ChangeableMailbox.WITHOUT_MOVE)] string capabilities, [Values] bool wasSyncedSince)
    {
        await using var mailbox = await ChangeableMailbox.CreateAsync(capabilities, 200);
        await mailbox.SyncAsync();
        var namesBefore = mailbox.Sync.Inbox.Mails.Select(mail => mail.Name).ToList();
        var moved = await mailbox.ChangeAsync(TO_PROJECTS, await mailbox.GetMailIdsInAsync("INBOX"));
        if (wasSyncedSince)
            await mailbox.SyncAsync();

        var preview = await mailbox.Service.PreviewUndoAsync((await mailbox.GetOverviewAsync(moved)).Change, TOKEN);
        var undone = await mailbox.UndoAsync(moved);
        var overview = await mailbox.GetOverviewAsync(moved);
        using (Assert.EnterMultipleScope())
        {
            Assert.That(preview, Is.EqualTo(new MailboxUndoPreview(202, 0, 0)));
            Assert.That(undone.Status, Is.EqualTo(MailboxChangeStatus.DONE));
            Assert.That(undone.Count(MailChangeResult.CHANGED), Is.EqualTo(202));
            Assert.That(undone.IsSyncRequested, Is.False);
            Assert.That(mailbox.Sync.Inbox.Mails.Select(mail => mail.Name), Is.EqualTo(namesBefore));
            Assert.That(mailbox.Sync.Projects.Mails.Select(mail => mail.Name), Is.EqualTo(new[] { "schedule" }));
            Assert.That(overview.Count(MailChangeState.UNDONE), Is.EqualTo(202));
            Assert.That(overview.UndoableCount, Is.Zero);
            await mailbox.AssertIndexFitsAsync(mailbox.Sync.Inbox, mailbox.Sync.Projects);
            await mailbox.AssertSyncFindsNothingAsync();
        }
    }

    /// <remarks>
    /// Before the change, one was unread, one flagged, one both, and one neither.
    /// </remarks>
    [Test]
    public async Task OnlyTheFlagsWhichHadChangedAreSetBack()
    {
        await using var mailbox = await ChangeableMailbox.CreateAsync();
        mailbox.Sync.Inbox.Add("unread", string.Empty);
        mailbox.Sync.Inbox.Add("flagged", @"\Seen \Flagged");
        mailbox.Sync.Inbox.Add("both", @"\Flagged");
        await mailbox.SyncAsync();

        var marked = await mailbox.ChangeAsync(MailChangeAction.Mark(true, true), await mailbox.GetMailIdsInAsync("INBOX"));
        mailbox.Sync.Inbox.SetFlags("offer", @"\Seen \Flagged \Answered");
        mailbox.Sync.Inbox.SetFlags("report", @"\Seen");
        var undone = await mailbox.UndoAsync(marked);
        var overview = await mailbox.GetOverviewAsync(marked);
        using (Assert.EnterMultipleScope())
        {
            Assert.That(marked.Count(MailChangeResult.CHANGED), Is.EqualTo(4));
            Assert.That(undone.Count(MailChangeResult.CHANGED), Is.EqualTo(3));
            Assert.That(undone.Count(MailChangeResult.ALREADY_DONE), Is.EqualTo(1), "The user had taken the flag from the report already.");
            Assert.That(overview.Count(MailChangeState.UNDONE), Is.EqualTo(4));
            Assert.That(overview.UndoableCount, Is.Zero);
            Assert.That(mailbox.Sync.Inbox.Mails.ToDictionary(mail => mail.Name, mail => mail.Flags), Is.EquivalentTo(new Dictionary<string, string>
            {
                ["offer"] = @"\Seen \Answered",
                ["report"] = @"\Seen",
                ["unread"] = string.Empty,
                ["flagged"] = @"\Seen \Flagged",
                ["both"] = @"\Flagged",
            }));

            await mailbox.AssertIndexFitsAsync(mailbox.Sync.Inbox);
        }
    }

    [Test]
    public async Task AMarkedMailGetsItsFlagsBackWhereverItLiesNow()
    {
        await using var mailbox = await ChangeableMailbox.CreateAsync(mailCount: 2);
        await mailbox.SyncAsync();
        var marked = await mailbox.ChangeAsync(MailChangeAction.Mark(true, null), await mailbox.FindMailsAsync("mail 0", "mail 1"));
        await mailbox.ChangeAsync(TO_PROJECTS, await mailbox.FindMailsAsync("mail 1"));
        var undone = await mailbox.UndoAsync(marked);
        using (Assert.EnterMultipleScope())
        {
            Assert.That(undone.Count(MailChangeResult.CHANGED), Is.EqualTo(2));
            Assert.That(mailbox.Sync.Projects.Mails.Single(mail => mail.Name is "mail 1").Flags, Is.Empty);
            Assert.That(mailbox.Sync.Inbox.Mails.Single(mail => mail.Name is "mail 0").Flags, Is.Empty);
            await mailbox.AssertIndexFitsAsync(mailbox.Sync.Inbox, mailbox.Sync.Projects);
        }
    }

    [Test]
    public async Task AMailWhichSomebodyMovedOnStaysThere()
    {
        await using var mailbox = await ChangeableMailbox.CreateAsync(mailCount: 3);
        var archive = mailbox.Sync.Mailbox.AddFolder("Archiv");
        await mailbox.SyncAsync();
        var moved = await mailbox.ChangeAsync(TO_PROJECTS, await mailbox.GetMailIdsInAsync("INBOX"));
        mailbox.Sync.Projects.Remove("mail 0");
        archive.Add("mail 0", string.Empty);
        mailbox.Sync.Projects.Remove("mail 1");
        await mailbox.SyncAsync();

        var change = (await mailbox.GetOverviewAsync(moved)).Change;
        var preview = await mailbox.Service.PreviewUndoAsync(change, TOKEN);
        var undone = await mailbox.UndoAsync(moved);
        using (Assert.EnterMultipleScope())
        {
            Assert.That(preview, Is.EqualTo(new MailboxUndoPreview(5, 1, 0)), "Nobody knows yet that the other mail was deleted.");
            Assert.That(undone.Count(MailChangeResult.CHANGED), Is.EqualTo(3));
            Assert.That(undone.Count(MailChangeResult.NOT_FOUND), Is.EqualTo(2));
            Assert.That(archive.Mails, Has.Count.EqualTo(1));
            Assert.That(mailbox.Sync.Inbox.Mails.Select(mail => mail.Name), Is.EquivalentTo(new[] { "offer", "report", "mail 2" }));
            Assert.That((await mailbox.GetOverviewAsync(moved)).UndoableCount, Is.EqualTo(2), "The user can try again after moving them back.");
            await mailbox.AssertIndexFitsAsync(mailbox.Sync.Inbox, mailbox.Sync.Projects, archive);
        }
    }

    [Test]
    public async Task TwoMovesInARowAreUndoneOneAfterTheOther()
    {
        await using var mailbox = await ChangeableMailbox.CreateAsync(mailCount: 3);
        var archive = mailbox.Sync.Mailbox.AddFolder("Archiv");
        await mailbox.SyncAsync();
        var mailIds = await mailbox.GetMailIdsInAsync("INBOX");
        var first = await mailbox.ChangeAsync(TO_PROJECTS, mailIds);
        var second = await mailbox.ChangeAsync(MailChangeAction.MoveTo("Archiv"), mailIds);
        var secondUndone = await mailbox.UndoAsync(second);
        var firstUndone = await mailbox.UndoAsync(first);
        using (Assert.EnterMultipleScope())
        {
            Assert.That(secondUndone.Count(MailChangeResult.CHANGED), Is.EqualTo(5));
            Assert.That(firstUndone.Count(MailChangeResult.CHANGED), Is.EqualTo(5));
            Assert.That(mailbox.Sync.Inbox.Mails, Has.Count.EqualTo(5));
            Assert.That(archive.Mails, Is.Empty);
            await mailbox.AssertIndexFitsAsync(mailbox.Sync.Inbox, mailbox.Sync.Projects, archive);
        }
    }

    /// <remarks>
    /// Only its flag had kept this mail in the index, which reaches back twelve months.
    /// </remarks>
    [Test]
    public async Task AMailWhichTheIndexHasForgottenComesBack([Values] bool isForgottenForGood)
    {
        await using var mailbox = await ChangeableMailbox.CreateAsync(movedMailPeriod: isForgottenForGood ? TimeSpan.Zero : null);
        mailbox.Configure(settings => settings with { MaxAge = MailboxMaxAge.LAST_12_MONTHS });
        mailbox.Sync.Inbox.Add("old contract", @"\Seen \Flagged", new DateTimeOffset(2020, 1, 2, 9, 0, 0, TimeSpan.Zero));
        await mailbox.SyncAsync();
        var marked = await mailbox.ChangeAsync(MailChangeAction.Mark(null, false), await mailbox.FindMailsAsync("old contract"));
        await mailbox.SyncAsync();

        var preview = await mailbox.Service.PreviewUndoAsync((await mailbox.GetOverviewAsync(marked)).Change, TOKEN);
        var undone = await mailbox.UndoAsync(marked);
        await mailbox.SyncAsync();
        using (Assert.EnterMultipleScope())
        {
            Assert.That(marked.LeftIndexCount, Is.EqualTo(1));
            Assert.That(preview, Is.EqualTo(new MailboxUndoPreview(1, 0, isForgottenForGood ? 1 : 0)));
            Assert.That(undone.Count(MailChangeResult.CHANGED), Is.EqualTo(1));
            Assert.That(undone.IsSyncRequested, Is.EqualTo(isForgottenForGood));
            Assert.That(mailbox.Sync.EmbeddedTexts, isForgottenForGood ? Has.Count.EqualTo(1) : Is.Empty);
            await mailbox.AssertIndexFitsAsync(mailbox.Sync.Inbox);
        }
    }

    /// <remarks>
    /// As after a crash: the journal says that a batch was about to be sent, and nobody has looked since.
    /// </remarks>
    [Test]
    public async Task ABatchNobodyLookedAfterIsSettledFirst([Values("UID MOVE", "UID COPY", "UID STORE", "UID EXPUNGE")] string lastCommand, [Values] bool wasCarriedOut, [Values] bool wasSyncedSince)
    {
        await using var mailbox = await ChangeableMailbox.CreateAsync(lastCommand is "UID MOVE" ? ChangeableMailbox.WITH_MOVE : ChangeableMailbox.WITHOUT_MOVE, 100);
        await mailbox.SyncAsync();
        var namesBefore = mailbox.Sync.Inbox.Mails.Select(mail => mail.Name).ToList();
        var server = mailbox.Sync.Mailbox;
        if (wasCarriedOut)
            server.AfterChange = Break;
        else
            server.BeforeChange = Break;

        var moved = await mailbox.ChangeAsync(TO_PROJECTS, await mailbox.GetMailIdsInAsync("INBOX"));
        server.AfterChange = null;
        server.BeforeChange = null;
        server.RefusesConnections = false;
        if (wasSyncedSince)
            await mailbox.SyncAsync();

        var pendingCount = (await mailbox.GetOverviewAsync(moved)).Count(MailChangeState.PENDING);
        var undone = await mailbox.UndoAsync(moved);
        var overview = await mailbox.GetOverviewAsync(moved);
        var wasOnlyCopied = lastCommand is "UID STORE" || (lastCommand is "UID COPY" && wasCarriedOut) || (lastCommand is "UID EXPUNGE" && !wasCarriedOut);
        using (Assert.EnterMultipleScope())
        {
            Assert.That(moved.Status, Is.EqualTo(MailboxChangeStatus.CONNECTION_FAILED));
            Assert.That(moved.Count(MailChangeResult.UNCERTAIN), Is.EqualTo(90));
            Assert.That(pendingCount, Is.EqualTo(90));
            Assert.That(undone.Status, Is.EqualTo(MailboxChangeStatus.DONE));
            Assert.That(overview.UndoableCount, Is.Zero);
            Assert.That(mailbox.Sync.Inbox.Mails.Select(mail => mail.Name), Is.EquivalentTo(namesBefore));
            Assert.That(mailbox.Sync.Inbox.Mails.Select(mail => mail.Flags), Has.None.Contains(@"\Deleted"));
            Assert.That(mailbox.Sync.Projects.Mails, Has.Count.EqualTo(wasOnlyCopied ? 91 : 1), "A copy stays, since only a mail which moved is taken back.");
            Assert.That(undone.Count(MailChangeResult.COPIED_ONLY), Is.EqualTo(wasOnlyCopied ? 90 : 0));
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
        var moved = await mailbox.ChangeAsync(TO_PROJECTS, await mailbox.GetMailIdsInAsync("INBOX"));
        var server = mailbox.Sync.Mailbox;
        if (wasCarriedOut)
            server.AfterChange = Break;
        else
            server.BeforeChange = Break;

        var firstAttempt = await mailbox.UndoAsync(moved);
        server.AfterChange = null;
        server.BeforeChange = null;
        server.RefusesConnections = false;
        var secondAttempt = await mailbox.UndoAsync(moved);
        using (Assert.EnterMultipleScope())
        {
            Assert.That(firstAttempt.Status, Is.EqualTo(MailboxChangeStatus.CONNECTION_FAILED));
            Assert.That(firstAttempt.Count(MailChangeResult.UNCERTAIN), Is.EqualTo(90));
            Assert.That(secondAttempt.Status, Is.EqualTo(MailboxChangeStatus.DONE));
            Assert.That(secondAttempt.Count(MailChangeResult.CHANGED), Is.EqualTo(102));
            Assert.That(mailbox.Sync.Inbox.Mails.Select(mail => mail.Name), Is.EquivalentTo(namesBefore));
            Assert.That(mailbox.Sync.Projects.Mails, Has.Count.EqualTo(1));
            Assert.That((await mailbox.GetOverviewAsync(moved)).Count(MailChangeState.UNDONE), Is.EqualTo(102));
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

    [Test]
    public async Task TheUserCanStopAndGoOnLater()
    {
        await using var mailbox = await ChangeableMailbox.CreateAsync(mailCount: 200);
        await mailbox.SyncAsync();
        var moved = await mailbox.ChangeAsync(TO_PROJECTS, await mailbox.GetMailIdsInAsync("INBOX"));
        var service = mailbox.Service;
        mailbox.Sync.Mailbox.BeforeChange = _ => service.StopUndo(moved.ChangeId!.Value);
        var stopped = await mailbox.UndoAsync(moved);
        mailbox.Sync.Mailbox.BeforeChange = null;
        var finished = await mailbox.UndoAsync(moved);
        using (Assert.EnterMultipleScope())
        {
            Assert.That(stopped.Status, Is.EqualTo(MailboxChangeStatus.STOPPED));
            Assert.That(stopped.Count(MailChangeResult.CHANGED), Is.EqualTo(90));
            Assert.That(finished.Count(MailChangeResult.CHANGED), Is.EqualTo(112));
            Assert.That(mailbox.Sync.Inbox.Mails, Has.Count.EqualTo(202));
        }
    }

    [Test]
    public async Task AChangeIsUndoneOnceAtATimeAndTellsHowFarItGot()
    {
        await using var mailbox = await ChangeableMailbox.CreateAsync(mailCount: 100, changeShare: TimeSpan.Zero);
        await mailbox.SyncAsync();
        var moved = await mailbox.ChangeAsync(TO_PROJECTS, await mailbox.GetMailIdsInAsync("INBOX"));
        var change = (await mailbox.GetOverviewAsync(moved)).Change;
        var service = mailbox.Service;
        var chatId = mailbox.ChatId;
        var states = new List<MailboxUndoState>();
        var attempts = new List<Task<MailboxChangeOutcome?>>();
        var listedCount = 1;
        service.UndoStateChanged += changeId => states.Add(service.GetUndoState(changeId)!);
        mailbox.Sync.Mailbox.BeforeChange = _ =>
        {
            attempts.Add(service.UndoAsync(change));
            listedCount = service.GetChangesAsync(chatId, TOKEN).GetAwaiter().GetResult().Count;
        };

        var undone = await mailbox.UndoAsync(moved);
        using (Assert.EnterMultipleScope())
        {
            Assert.That(await Task.WhenAll(attempts), Is.All.Null);
            Assert.That(attempts, Has.Count.EqualTo(2));
            Assert.That(listedCount, Is.EqualTo(1), "A change which is being undone stays in the list, so that its progress shows.");
            Assert.That(states.Where(state => state is { IsRunning: true, Progress.IsWaiting: false }).Select(state => state.Progress).Distinct(), Is.EqualTo(new[] { new MailboxChangeProgress(0, 102, false), new MailboxChangeProgress(90, 102, false), new MailboxChangeProgress(102, 102, false) }));
            Assert.That(states[^1].Outcome, Is.SameAs(undone));
            Assert.That(states[^1].IsRunning, Is.False);
        }
    }

    [Test]
    public async Task WithoutTheOldFolderTheMailsStay()
    {
        await using var mailbox = await ChangeableMailbox.CreateAsync();
        var archive = mailbox.Sync.Mailbox.AddFolder("Archiv");
        archive.Add("contract");
        await mailbox.SyncAsync();
        var moved = await mailbox.ChangeAsync(TO_PROJECTS, await mailbox.FindMailsAsync("contract"));
        mailbox.Sync.Mailbox.DeleteFolder(archive);
        var undone = await mailbox.UndoAsync(moved);
        using (Assert.EnterMultipleScope())
        {
            Assert.That(undone.Status, Is.EqualTo(MailboxChangeStatus.DONE));
            Assert.That(undone.Count(MailChangeResult.FOLDER_MISSING), Is.EqualTo(1));
            Assert.That(mailbox.Sync.Projects.Mails, Has.Count.EqualTo(2));
        }
    }

    /// <remarks>
    /// Such as a mail at Gmail which was archived, and which the AI then sorted into a folder.
    /// </remarks>
    [Test]
    public async Task AMailGoesBackIntoTheFolderForAllMails()
    {
        await using var mailbox = await ChangeableMailbox.CreateAsync();
        var allMails = mailbox.Sync.Mailbox.AddFolder("Alle", @"\HasNoChildren \All");
        allMails.Add("archived");
        await mailbox.SyncAsync();
        var moved = await mailbox.ChangeAsync(TO_PROJECTS, await mailbox.FindMailsAsync("archived"));
        var undone = await mailbox.UndoAsync(moved);
        using (Assert.EnterMultipleScope())
        {
            Assert.That(undone.Count(MailChangeResult.CHANGED), Is.EqualTo(1));
            Assert.That(allMails.Mails, Has.Count.EqualTo(1));
            await mailbox.AssertIndexFitsAsync(allMails, mailbox.Sync.Projects);
        }
    }

    [Test]
    public async Task AMailInTwoFoldersCountsOnce()
    {
        await using var mailbox = await ChangeableMailbox.CreateAsync();
        mailbox.Sync.Inbox.Add("invitation", string.Empty);
        mailbox.Sync.Projects.Add("invitation", string.Empty);
        await mailbox.SyncAsync();
        var marked = await mailbox.ChangeAsync(MailChangeAction.Mark(true, null), await mailbox.FindMailsAsync("invitation"));
        var before = await mailbox.GetOverviewAsync(marked);
        var undone = await mailbox.UndoAsync(marked);
        using (Assert.EnterMultipleScope())
        {
            Assert.That(before.UndoableCount, Is.EqualTo(1));
            Assert.That(undone.Results, Has.Count.EqualTo(1));
            Assert.That(undone.Count(MailChangeResult.CHANGED), Is.EqualTo(1));
            Assert.That(mailbox.Sync.Inbox.Mails.Concat(mailbox.Sync.Projects.Mails).Where(mail => mail.Name is "invitation").Select(mail => mail.Flags), Is.All.Empty);
        }
    }
}