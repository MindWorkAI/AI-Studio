using AIStudio.Tools.Databases.ProvenanceStore;
using AIStudio.Tools.Mail;
using AIStudio.Tools.Services.MailboxChanges;

using Microsoft.Extensions.Logging.Abstractions;

namespace AIStudio.Tests.Tools.Mail;

/// <summary>
/// Checks that the AI creates and renames folders, that the indexes and the journal follow, and that a broken connection never leads to a second try.
/// </summary>
/// <remarks>
/// The scripted server knows no command which removes a folder. A test fails when AI Studio sends one.
/// </remarks>
[TestFixture]
public sealed class MailboxFolderServiceTests
{
    /// <summary>
    /// The folder "Prüfung" as the server writes it.
    /// </summary>
    private const string REVIEW_ON_SERVER = "Pr&APw-fung";

    private static readonly CancellationToken TOKEN = CancellationToken.None;

    [Test]
    public async Task TheAIFindsANewFolderRightAwayAndMovesMailsThere()
    {
        await using var mailbox = await ChangeableMailbox.CreateAsync();
        await mailbox.SyncAsync();

        var created = await mailbox.FolderService.CreateAsync(MailboxSync.MAILBOX_ID, "Projekte", "Prüfung", TOKEN);
        var storedFolder = (await mailbox.Sync.GetStoredFoldersAsync()).Single(folder => folder.Path == "Projekte/Prüfung");
        var moved = await mailbox.ChangeAsync(MailChangeAction.MoveTo("Projekte/Prüfung"), await mailbox.FindMailsAsync("offer"));

        using (Assert.EnterMultipleScope())
        {
            Assert.That(created, Is.EqualTo(new MailFolderOutcome(MailboxChangeStatus.DONE, "Projekte/Prüfung")));
            Assert.That(mailbox.Access.RequestedSyncs, Is.Zero, "The index knows all there is to know.");
            Assert.That(storedFolder.InitialSyncCompletedUtc, Is.Not.Null);
            Assert.That(mailbox.Sync.Mailbox.SubscribedFolders, Is.EqualTo(new[] { $"Projekte/{REVIEW_ON_SERVER}" }));
            Assert.That(moved.Status, Is.EqualTo(MailboxChangeStatus.DONE));
            Assert.That(await mailbox.GetMailIdsInAsync("Projekte/Prüfung"), Has.Count.EqualTo(1));
            await mailbox.AssertSyncFindsNothingAsync();
        }
    }

    [TestCase("", null, ExpectedResult = "Ablage")]
    [TestCase("Projekte", null, ExpectedResult = "Projekte/Ablage")]
    [TestCase("Projekte", "Projekte/Alpha", ExpectedResult = "Projekte/Alpha/Ablage")]
    public async Task<string?> WithoutAPlaceTheFolderGoesIntoTheRoot(string rootFolder, string? parentFolderPath)
    {
        await using var mailbox = await ChangeableMailbox.CreateAsync();
        mailbox.Sync.Mailbox.AddFolder("Projekte/Alpha");
        mailbox.Configure(settings => settings with { RootFolder = rootFolder });
        var outcome = await mailbox.FolderService.CreateAsync(MailboxSync.MAILBOX_ID, parentFolderPath, "Ablage", TOKEN);

        Assert.That(mailbox.Sync.Mailbox.Folders.Select(folder => folder.Name), Does.Contain(outcome.FolderPath));
        return outcome.FolderPath;
    }

    [TestCase("Projekte", "Alpha", ExpectedResult = MailboxChangeStatus.FOLDER_NAME_TAKEN)]
    [TestCase("Projekte", MailDeletionFolder.DEFAULT_NAME, ExpectedResult = MailboxChangeStatus.FOLDER_NAME_RESERVED)]
    [TestCase("Projekte", "Eins/Zwei", ExpectedResult = MailboxChangeStatus.FOLDER_NAME_INVALID)]
    [TestCase("Papierkorb", "Neu", ExpectedResult = MailboxChangeStatus.FOLDER_NOT_AVAILABLE)]
    public async Task<MailboxChangeStatus> NothingIsSentWhenTheFolderCannotComeAbout(string parentFolderPath, string name)
    {
        await using var mailbox = await ChangeableMailbox.CreateAsync();
        mailbox.Sync.Mailbox.AddFolder("Projekte/Alpha");
        mailbox.Sync.Mailbox.AddFolder("Papierkorb", @"\Trash");
        mailbox.Sync.Mailbox.BeforeChange = command => Assert.Fail($"The server got the command '{command}'.");
        var outcome = await mailbox.FolderService.CreateAsync(MailboxSync.MAILBOX_ID, parentFolderPath, name, TOKEN);

        Assert.That(outcome, Is.EqualTo(new MailFolderOutcome(outcome.Status)));
        return outcome.Status;
    }

    [Test]
    public async Task ARefusedFolderIsNoFolder([Values] bool isRenamed)
    {
        await using var mailbox = await ChangeableMailbox.CreateAsync();
        await mailbox.SyncAsync();
        mailbox.Sync.Mailbox.RefusesNewFolders = true;
        var outcome = await ChangeAsync(mailbox, isRenamed);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(outcome, Is.EqualTo(new MailFolderOutcome(MailboxChangeStatus.FOLDER_REFUSED)));
            Assert.That(mailbox.Access.RequestedSyncs, Is.Zero);
            await mailbox.AssertIndexFitsAsync(mailbox.Sync.Inbox, mailbox.Sync.Projects);
        }
    }

    /// <remarks>
    /// The command never arrived, and nobody sends it again: another program may have used the time.
    /// </remarks>
    [Test]
    public async Task AConnectionWhichBreaksBeforeTheCommandChangesNothing([Values] bool isRenamed)
    {
        await using var mailbox = await ChangeableMailbox.CreateAsync();
        await mailbox.SyncAsync();
        var commands = BreakConnection(mailbox, true);
        var outcome = await ChangeAsync(mailbox, isRenamed);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(outcome, Is.EqualTo(new MailFolderOutcome(MailboxChangeStatus.CONNECTION_FAILED)));
            Assert.That(commands, Has.Count.EqualTo(1));
            Assert.That(mailbox.Sync.Mailbox.Folders.Select(folder => folder.Name), Is.EqualTo(new[] { "INBOX", "Projekte" }));
            await mailbox.AssertIndexFitsAsync(mailbox.Sync.Inbox, mailbox.Sync.Projects);
        }
    }

    [Test]
    public async Task AConnectionWhichBreaksAfterTheCommandStillLeadsToTheFolder([Values] bool isRenamed)
    {
        await using var mailbox = await ChangeableMailbox.CreateAsync();
        await mailbox.SyncAsync();
        var commands = BreakConnection(mailbox, false);
        var outcome = await ChangeAsync(mailbox, isRenamed);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(outcome.Status, Is.EqualTo(MailboxChangeStatus.DONE));
            Assert.That(outcome.FolderPath, Is.EqualTo("Ablage"));
            Assert.That(outcome.IsIndexBehind, Is.False);
            Assert.That(commands, Has.Count.EqualTo(1));
            Assert.That((await mailbox.Sync.GetStoredFoldersAsync()).Select(folder => folder.Path), Does.Contain("Ablage"));
            await mailbox.AssertSyncFindsNothingAsync();
        }
    }

    /// <remarks>
    /// Nobody can look what became of the command, so only the next sync can tell.
    /// </remarks>
    [Test]
    public async Task ALostConnectionLeavesTheEndOpen([Values] bool isRenamed)
    {
        await using var mailbox = await ChangeableMailbox.CreateAsync();
        await mailbox.SyncAsync();
        var server = mailbox.Sync.Mailbox;
        server.AfterChange = _ =>
        {
            server.RefusesConnections = true;
            throw new IOException("The connection broke.");
        };

        Assert.That(await ChangeAsync(mailbox, isRenamed), Is.EqualTo(new MailFolderOutcome(MailboxChangeStatus.FOLDER_UNCERTAIN, IsIndexBehind: true, IsSyncRequested: true)));
    }

    [Test]
    public async Task AStoppedChangeSendsNothing([Values] bool isRenamed)
    {
        await using var mailbox = await ChangeableMailbox.CreateAsync();
        using var stopSource = new CancellationTokenSource();
        await stopSource.CancelAsync();
        mailbox.Sync.Mailbox.BeforeChange = command => Assert.Fail($"The server got the command '{command}'.");

        Assert.That(await ChangeAsync(mailbox, isRenamed, stopSource.Token), Is.EqualTo(new MailFolderOutcome(MailboxChangeStatus.STOPPED)));
    }

    [Test]
    public async Task WhoeverStopsTooLateGetsTheFolderAllTheSame([Values] bool isRenamed)
    {
        await using var mailbox = await ChangeableMailbox.CreateAsync();
        var stopSource = new CancellationTokenSource();
        mailbox.Sync.Mailbox.BeforeChange = _ => stopSource.Cancel();

        Assert.That((await ChangeAsync(mailbox, isRenamed, stopSource.Token)).Status, Is.EqualTo(MailboxChangeStatus.DONE));
    }

    /// <remarks>
    /// More than a hundred mails would make the next sync ask the user, if it took them for deleted ones.
    /// </remarks>
    [Test]
    public async Task ARenamedFolderKeepsItsMailsInEveryIndex([Values] bool renamingVoidsUids)
    {
        await using var mailbox = await ChangeableMailbox.CreateAsync();
        var review = mailbox.Sync.Mailbox.AddFolder($"Projekte/{REVIEW_ON_SERVER}");
        var japan = mailbox.Sync.Mailbox.AddFolder($"Projekte/{REVIEW_ON_SERVER}/&ZeVnLA-");
        for (var number = 0; number < 120; number++)
            review.Add($"review {number}");

        japan.Add("kyoto");
        await mailbox.SyncAsync();
        await mailbox.AddOtherMailboxAsync();
        mailbox.Sync.Mailbox.RenamingVoidsUids = renamingVoidsUids;
        mailbox.Sync.Mailbox.Subscribe(review.Name);
        var renamed = await mailbox.FolderService.RenameAsync(MailboxSync.MAILBOX_ID, "Projekte/Prüfung", "Ablage ß", TOKEN);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(renamed, Is.EqualTo(new MailFolderOutcome(MailboxChangeStatus.DONE, "Projekte/Ablage ß", IsSyncRequested: true)));
            Assert.That(japan.Name, Is.EqualTo("Projekte/Ablage &AN8-/&ZeVnLA-"));
            Assert.That(mailbox.Sync.Mailbox.SubscribedFolders, Is.EqualTo(new[] { "Projekte/Ablage &AN8-" }));
            Assert.That(mailbox.Access.RequestedSyncIds, Is.EqualTo(new[] { MailboxSync.MAILBOX_ID, ChangeableMailbox.OTHER_MAILBOX_ID }));
            foreach (var mailboxId in new[] { MailboxSync.MAILBOX_ID, ChangeableMailbox.OTHER_MAILBOX_ID })
            {
                Assert.That(await CountMailsAsync(mailbox, mailboxId, "Projekte/Ablage ß"), Is.EqualTo(120));
                Assert.That(await CountMailsAsync(mailbox, mailboxId, "Projekte/Ablage ß/日本"), Is.EqualTo(1));
                Assert.That(await CountMailsAsync(mailbox, mailboxId, "Projekte/Prüfung"), Is.Zero);
            }

            await mailbox.AssertSyncFindsNothingAsync();
            await mailbox.SyncOtherMailboxAsync();
            Assert.That(mailbox.Sync.EmbeddedTexts, Is.Empty);
            Assert.That(await CountMailsAsync(mailbox, MailboxSync.MAILBOX_ID, "Projekte/Ablage ß"), Is.EqualTo(120));
            Assert.That(await CountMailsAsync(mailbox, ChangeableMailbox.OTHER_MAILBOX_ID, "Projekte/Ablage ß"), Is.EqualTo(120));
        }
    }

    [Test]
    public async Task AnEarlierMoveCanStillBeUndone([Values] bool wasSyncedSince)
    {
        await using var mailbox = await ChangeableMailbox.CreateAsync(mailCount: 3);
        await mailbox.SyncAsync();
        var moved = await mailbox.ChangeAsync(MailChangeAction.MoveTo("Projekte"), await mailbox.FindMailsAsync("mail 0", "mail 2"));
        var renamed = await mailbox.FolderService.RenameAsync(MailboxSync.MAILBOX_ID, "Projekte", "Ablage", TOKEN);
        if (wasSyncedSince)
            await mailbox.AssertSyncFindsNothingAsync();

        var undone = await mailbox.UndoAsync(moved);
        using (Assert.EnterMultipleScope())
        {
            Assert.That(renamed.LostEarlierChanges, Is.False);
            Assert.That(undone.Status, Is.EqualTo(MailboxChangeStatus.DONE));
            Assert.That(undone.Count(MailChangeResult.CHANGED), Is.EqualTo(2));
            Assert.That(mailbox.Sync.Inbox.Mails, Has.Count.EqualTo(5));
            Assert.That(mailbox.Sync.Projects.Mails, Has.Count.EqualTo(1));
            await mailbox.AssertIndexFitsAsync(mailbox.Sync.Inbox, mailbox.Sync.Projects);
        }
    }

    [Test]
    public async Task OnlyTheCaseOfANameMayChange()
    {
        await using var mailbox = await ChangeableMailbox.CreateAsync();
        await mailbox.SyncAsync();
        var renamed = await mailbox.FolderService.RenameAsync(MailboxSync.MAILBOX_ID, "Projekte", "PROJEKTE", TOKEN);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(renamed.FolderPath, Is.EqualTo("PROJEKTE"));
            await mailbox.AssertIndexFitsAsync(mailbox.Sync.Projects);
            await mailbox.AssertSyncFindsNothingAsync();
        }
    }

    /// <remarks>
    /// The server writes an umlaut as a single character, while the model sent the letter and its dots.
    /// </remarks>
    [Test]
    public async Task TheServerDecidesHowANameIsWritten([Values] bool isRenamed)
    {
        await using var mailbox = await ChangeableMailbox.CreateAsync();
        await mailbox.SyncAsync();
        var server = mailbox.Sync.Mailbox;
        server.AfterChange = _ => server.Folders.Single(folder => folder.Name.StartsWith("Pru", StringComparison.Ordinal)).Name = REVIEW_ON_SERVER;
        var outcome = isRenamed
            ? await mailbox.FolderService.RenameAsync(MailboxSync.MAILBOX_ID, "Projekte", "Pru\u0308fung", TOKEN)
            : await mailbox.FolderService.CreateAsync(MailboxSync.MAILBOX_ID, null, "Pru\u0308fung", TOKEN);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(outcome.Status, Is.EqualTo(MailboxChangeStatus.DONE));
            Assert.That(outcome.FolderPath, Is.EqualTo("Prüfung"));
            Assert.That((await mailbox.Sync.GetStoredFoldersAsync()).Select(folder => folder.Path), Does.Contain("Prüfung"));
            await mailbox.AssertSyncFindsNothingAsync();
        }
    }

    [Test]
    public async Task AFolderTheOtherMailboxReliesOnKeepsItsName([Values] bool isRootFolder)
    {
        await using var mailbox = await ChangeableMailbox.CreateAsync();
        mailbox.Sync.Mailbox.AddFolder("Ablage");
        await mailbox.SyncAsync();
        await mailbox.AddOtherMailboxAsync(settings => isRootFolder ? settings with { RootFolder = "Projekte" } : settings with { DeletionFolder = "Projekte" });
        mailbox.Sync.Mailbox.BeforeChange = command => Assert.Fail($"The server got the command '{command}'.");

        Assert.That(
            (await mailbox.FolderService.RenameAsync(MailboxSync.MAILBOX_ID, "Projekte", "Neu", TOKEN)).Status,
            Is.EqualTo(isRootFolder ? MailboxChangeStatus.FOLDER_KEEPS_NAME : MailboxChangeStatus.FOLDER_NOT_AVAILABLE));
    }

    [Test]
    public async Task WithoutTheJournalNoFolderGetsAnotherName()
    {
        await using var mailbox = await ChangeableMailbox.CreateAsync();
        mailbox.HasJournal = false;
        var renamed = await ChangeAsync(mailbox, true);
        var created = await ChangeAsync(mailbox, false);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(renamed, Is.EqualTo(new MailFolderOutcome(MailboxChangeStatus.NOT_UNDOABLE)));
            Assert.That(created.Status, Is.EqualTo(MailboxChangeStatus.DONE), "No earlier change names a new folder.");
            Assert.That(mailbox.Access.Leases, Is.EqualTo(1));
        }
    }

    /// <remarks>
    /// The index still knows a folder which somebody removed from the server. What became of its mails is for the sync to find out.
    /// </remarks>
    [Test]
    public async Task ANewFolderWithTheNameOfARemovedOneWaitsForTheSync([Values] bool allowsSync)
    {
        await using var mailbox = await ChangeableMailbox.CreateAsync();
        await mailbox.SyncAsync();
        mailbox.Sync.Mailbox.DeleteFolder(mailbox.Sync.Projects);
        var service = new MailboxFolderService(new SyncedMailboxAccess(mailbox.Sync) { AllowsSync = allowsSync }, _ => Task.FromResult<ProvenanceStoreClient?>(null), NullLogger<MailboxFolderService>.Instance);

        Assert.That(
            await service.CreateAsync(MailboxSync.MAILBOX_ID, null, "Projekte", TOKEN),
            Is.EqualTo(new MailFolderOutcome(MailboxChangeStatus.DONE, "Projekte", IsIndexBehind: true, IsSyncRequested: allowsSync)));
    }

    [Test]
    public async Task TheLogNamesNoFolder()
    {
        await using var mailbox = await ChangeableMailbox.CreateAsync();
        await mailbox.SyncAsync();
        await mailbox.FolderService.CreateAsync(MailboxSync.MAILBOX_ID, null, "Ablage", TOKEN);
        await mailbox.FolderService.RenameAsync(MailboxSync.MAILBOX_ID, "Ablage", "Archiv", TOKEN);

        var lines = mailbox.Log.Entries.Select(entry => entry.Message).ToList();
        using (Assert.EnterMultipleScope())
        {
            Assert.That(lines, Has.Count.EqualTo(2));
            Assert.That(lines, Has.None.Contains("Ablage"));
            Assert.That(lines, Has.None.Contains("Archiv"));
        }
    }

    /// <summary>
    /// Creates the folder "Ablage", or gives this name to the folder "Projekte".
    /// </summary>
    private static Task<MailFolderOutcome> ChangeAsync(ChangeableMailbox mailbox, bool isRenamed, CancellationToken stopToken = default) => isRenamed
        ? mailbox.FolderService.RenameAsync(MailboxSync.MAILBOX_ID, "Projekte", "Ablage", stopToken)
        : mailbox.FolderService.CreateAsync(MailboxSync.MAILBOX_ID, null, "Ablage", stopToken);

    /// <summary>
    /// Lets the connection break with the first command which changes a folder.
    /// </summary>
    /// <returns>The commands which change a folder, as far as they arrived or were on their way.</returns>
    private static List<string> BreakConnection(ChangeableMailbox mailbox, bool isBeforeCommand)
    {
        var commands = new List<string>();
        mailbox.Sync.Mailbox.BeforeChange = command =>
        {
            commands.Add(command);
            BreakIf(isBeforeCommand);
        };

        mailbox.Sync.Mailbox.AfterChange = _ => BreakIf(!isBeforeCommand);
        return commands;

        void BreakIf(bool isItsTurn)
        {
            if (isItsTurn && commands.Count is 1)
                throw new IOException("The connection broke.");
        }
    }

    private static async Task<int> CountMailsAsync(ChangeableMailbox mailbox, string mailboxId, string folderPath) => (await mailbox.Sync.Store.Client.GetMailLocationsAsync(mailboxId, folderPath, TOKEN)).Count;
}