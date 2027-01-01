using AIStudio.Settings.DataModel;
using AIStudio.Tools.Databases.IndexStore;
using AIStudio.Tools.Mail;

using Microsoft.Extensions.Logging.Abstractions;

namespace AIStudio.Tests.Tools.Mail;

/// <summary>
/// Checks what AI Studio sends to a mail server to mark and move mails, and that it never touches another one.
/// </summary>
/// <remarks>
/// A mistake here costs somebody real mails. IMAP has two commands which remove every mail marked for
/// deletion, whoever marked it, so no test may ever see one of them.
/// </remarks>
[TestFixture]
public sealed class MailServerChangeTests
{
    private const string BASIC_CAPABILITIES = "IMAP4rev1 SASL-IR AUTH=PLAIN NAMESPACE UNSELECT";

    private static readonly DataSourceMailbox MAILBOX = new()
    {
        Id = "2c5e8f1a-7b3d-4e9c-8a6f-1d2b3c4d5e6f",
        Host = "imap.example.org",
        Username = "erika.musterfrau@example.org",
    };

    /// <summary>
    /// The folders of a mailbox which has three mails in the inbox and one in the archive.
    /// </summary>
    private sealed record TestFolders(ScriptedMailFolder Inbox, ScriptedMailFolder Archive);

    [Test]
    public async Task MarkingChangesOnlyTheNamedMailsAndFlags()
    {
        var mailbox = new ScriptedMailbox(BASIC_CAPABILITIES);
        var inbox = mailbox.AddFolder("INBOX");
        inbox.Add("offer", string.Empty);
        inbox.Add("report", @"\Answered \Flagged");
        inbox.Add("schedule", string.Empty);

        var server = mailbox.CreateServer();
        await using var connector = await ConnectAsync(server);
        var folder = await connector.OpenFolderForChangesAsync("INBOX", CancellationToken.None);
        await connector.SetFlagsAsync([1, 2], true, false, CancellationToken.None);
        var flags = await connector.FetchFlagsAsync([1, 2, 3], null, CancellationToken.None);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(folder, Is.EqualTo(new MailFolderForChanges(new(7, 4, null, 3, 0), true, true, false)));
            Assert.That(flags[1], Is.EqualTo(new MailFlags(true, false, false)));
            Assert.That(flags[2], Is.EqualTo(new MailFlags(true, false, true)));
            Assert.That(flags[3], Is.EqualTo(new MailFlags(false, false, false)));
            Assert.That(server.Commands.Where(command => command.StartsWith("UID STORE", StringComparison.Ordinal)), Is.EqualTo(new[] { @"UID STORE 1:2 +FLAGS.SILENT (\Seen)", @"UID STORE 1:2 -FLAGS.SILENT (\Flagged)" }));
        }
    }

    [Test]
    public async Task AServerWithMoveMovesInOneStep()
    {
        var mailbox = new ScriptedMailbox($"{BASIC_CAPABILITIES} MOVE UIDPLUS");
        var folders = AddFolders(mailbox);

        var server = mailbox.CreateServer();
        await using var connector = await ConnectAsync(server);
        var folder = await connector.OpenFolderForChangesAsync("INBOX", CancellationToken.None);
        var result = await connector.MoveMailsAsync([1, 3], "Archiv", CancellationToken.None);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(folder.CanMoveMails, Is.True);
            Assert.That(result.NewUids, Is.EquivalentTo(new Dictionary<long, long> { [1] = 2, [3] = 3 }));
            Assert.That(result.TargetUidValidity, Is.EqualTo(9));
            Assert.That(Names(folders.Inbox), Is.EqualTo(new[] { "report" }));
            Assert.That(Names(folders.Archive), Is.EqualTo(new[] { "minutes", "offer", "schedule" }));
            Assert.That(server.Commands, Has.None.Contains("COPY").And.None.Contains("EXPUNGE").And.None.Contains("STORE"));
        }
    }

    /// <remarks>
    /// The mail which somebody else marked for deletion is the point of this test: a move must not remove it for good.
    /// </remarks>
    [Test]
    public async Task AServerWithoutMoveCopiesAndRemovesExactlyTheCopiedMails()
    {
        var mailbox = new ScriptedMailbox($"{BASIC_CAPABILITIES} UIDPLUS");
        var folders = AddFolders(mailbox);
        folders.Inbox.SetFlags("report", @"\Seen \Deleted");

        var server = mailbox.CreateServer();
        await using var connector = await ConnectAsync(server);
        await connector.OpenFolderForChangesAsync("INBOX", CancellationToken.None);
        var result = await connector.MoveMailsAsync([1, 3], "Archiv", CancellationToken.None);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(result.NewUids, Is.EquivalentTo(new Dictionary<long, long> { [1] = 2, [3] = 3 }));
            Assert.That(Names(folders.Inbox), Is.EqualTo(new[] { "report" }));
            Assert.That(folders.Archive.Mails.Select(mail => $"{mail.Name} {mail.Flags}"), Is.EqualTo(new[] { @"minutes \Seen", @"offer \Flagged", @"schedule \Seen" }), "The copies carry the flags the mails had, and no mark for deletion.");
            Assert.That(server.Commands.Where(command => command.StartsWith("UID", StringComparison.Ordinal)), Is.EqualTo(new[]
            {
                "UID COPY 1,3 Archiv",
                @"UID STORE 1,3 +FLAGS.SILENT (\Deleted)",
                "UID EXPUNGE 1,3",
            }));
        }
    }

    [Test]
    public async Task AMailWithoutAConfirmedCopyStaysWhereItIs()
    {
        var mailbox = new ScriptedMailbox($"{BASIC_CAPABILITIES} UIDPLUS") { TellsNewUids = false };
        var folders = AddFolders(mailbox);

        var server = mailbox.CreateServer();
        await using var connector = await ConnectAsync(server);
        await connector.OpenFolderForChangesAsync("INBOX", CancellationToken.None);
        var result = await connector.MoveMailsAsync([1, 3], "Archiv", CancellationToken.None);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(result.NewUids, Is.Empty);
            Assert.That(result.TargetUidValidity, Is.Null);
            Assert.That(Names(folders.Inbox), Is.EqualTo(new[] { "offer", "report", "schedule" }));
            Assert.That(server.Commands, Has.None.Contains("EXPUNGE").And.None.Contains("STORE"));
        }
    }

    [TestCase("", Description = "The IMAP client would clear the marks of other mails and remove every marked mail of the folder.")]
    [TestCase(" MOVE", Description = "The IMAP client would name the mails by their positions.")]
    public async Task AServerWhichCannotRemoveSingleMailsMovesNone(string capability)
    {
        var mailbox = new ScriptedMailbox($"{BASIC_CAPABILITIES}{capability}");
        AddFolders(mailbox);

        var server = mailbox.CreateServer();
        await using var connector = await ConnectAsync(server);
        var folder = await connector.OpenFolderForChangesAsync("INBOX", CancellationToken.None);
        server.ForgetCommands();

        using (Assert.EnterMultipleScope())
        {
            Assert.That(connector.MovesMailsSafely, Is.False);
            Assert.That(folder, Is.EqualTo(folder with { KeepsSeenFlag = true, KeepsFlaggedFlag = true, CanMoveMails = false }), "Marking mails works all the same.");
            await Assert.ThatAsync(() => connector.MoveMailsAsync([1], "Archiv", CancellationToken.None), Throws.InvalidOperationException);
            await Assert.ThatAsync(() => connector.RemoveCopiedMailsAsync([1], CancellationToken.None), Throws.InvalidOperationException);
            Assert.That(server.Commands, Is.Empty);
        }
    }

    [Test]
    public async Task AFolderTellsWhatTheServerKeeps()
    {
        var mailbox = new ScriptedMailbox($"{BASIC_CAPABILITIES} UIDPLUS");
        var folders = AddFolders(mailbox);
        folders.Inbox.IsReadOnly = true;
        folders.Archive.PermanentFlags = @"\Seen";

        await using var connector = await ConnectAsync(mailbox.CreateServer());
        var readOnlyFolder = await connector.OpenFolderForChangesAsync("INBOX", CancellationToken.None);
        var limitedFolder = await connector.OpenFolderForChangesAsync("Archiv", CancellationToken.None);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(readOnlyFolder, Is.EqualTo(readOnlyFolder with { KeepsSeenFlag = false, KeepsFlaggedFlag = false, CanMoveMails = false }));
            Assert.That(limitedFolder, Is.EqualTo(limitedFolder with { KeepsSeenFlag = true, KeepsFlaggedFlag = false, CanMoveMails = false }), "Without the mark for deletion, a copied mail would stay in both folders.");
        }
    }

    [Test]
    public async Task ABrokenConnectionSaysNothingAboutTheMails([Values] bool breaksBefore)
    {
        var mailbox = new ScriptedMailbox($"{BASIC_CAPABILITIES} MOVE UIDPLUS");
        var folders = AddFolders(mailbox);
        if (breaksBefore)
            mailbox.BeforeChange = _ => throw new IOException("The connection broke.");
        else
            mailbox.AfterChange = _ => throw new IOException("The connection broke.");

        await using var connector = await ConnectAsync(mailbox.CreateServer());
        await connector.OpenFolderForChangesAsync("INBOX", CancellationToken.None);
        var exception = await Assert.ThrowsAsync<MailboxConnectionException>(() => connector.MoveMailsAsync([1, 3], "Archiv", CancellationToken.None));

        using (Assert.EnterMultipleScope())
        {
            Assert.That(exception?.Failure, Is.EqualTo(MailboxConnectionFailure.NETWORK_UNAVAILABLE), "It is the same failure either way, so the caller has to look.");
            Assert.That(folders.Inbox.Mails, Has.Count.EqualTo(breaksBefore ? 3 : 1));
            Assert.That(folders.Archive.Mails, Has.Count.EqualTo(breaksBefore ? 1 : 3));
        }
    }

    [Test]
    public async Task AMoveWhichBrokeOffCanBeCompletedOrTakenBack()
    {
        var mailbox = new ScriptedMailbox($"{BASIC_CAPABILITIES} UIDPLUS");
        var folders = AddFolders(mailbox);
        folders.Inbox.SetFlags("offer", @"\Seen \Deleted");
        folders.Inbox.SetFlags("schedule", @"\Seen \Deleted");

        await using var connector = await ConnectAsync(mailbox.CreateServer());
        await connector.OpenFolderForChangesAsync("INBOX", CancellationToken.None);
        await connector.RemoveCopiedMailsAsync([1], CancellationToken.None);
        await connector.KeepMailsAsync([3], CancellationToken.None);

        Assert.That(folders.Inbox.Mails.Select(mail => $"{mail.Name} {mail.Flags}"), Is.EqualTo(new[] { @"report \Seen", @"schedule \Seen" }));
    }

    [Test]
    public async Task AFolderNameBeyondAsciiReachesTheServerInItsEncoding()
    {
        var server = new ScriptedImapServer($"{BASIC_CAPABILITIES} MOVE UIDPLUS");
        server.Answer("LIST \"\" \"Pr&APw-fung", """* LIST (\HasNoChildren) "/" "Pr&APw-fung M&AOQ-rz &ZeVnLA-" """);
        server.Answer("SELECT INBOX", "* 1 EXISTS", "* OK [UIDVALIDITY 7] UIDs valid", "OK [READ-WRITE] Done");
        server.Answer("UID MOVE ", "* OK [COPYUID 9 1 5] Moved", "* 1 EXPUNGE");

        await using var connector = await ConnectAsync(server);
        await connector.OpenFolderForChangesAsync("INBOX", CancellationToken.None);
        var result = await connector.MoveMailsAsync([1], "Prüfung März 日本", CancellationToken.None);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(server.Commands[^1], Is.EqualTo("UID MOVE 1 \"Pr&APw-fung M&AOQ-rz &ZeVnLA-\""));
            Assert.That(result.NewUids[1], Is.EqualTo(5));
        }
    }

    [TestCase("", "Quotes 2027", "Quotes 2027", "Quotes 2027")]
    [TestCase("", "Prüfung 日本", "Pr&APw-fung &ZeVnLA-", "Prüfung 日本")]
    [TestCase("Archiv", "Quotes 2027", "Archiv/Quotes 2027", "Archiv/Quotes 2027")]
    public async Task OtherMailProgramsShowANewFolder(string parentPath, string name, string nameOnServer, string path)
    {
        var mailbox = new ScriptedMailbox(BASIC_CAPABILITIES);
        AddFolders(mailbox);

        await using var connector = await ConnectAsync(mailbox.CreateServer());
        var folder = await connector.CreateFolderAsync(parentPath, name, CancellationToken.None);
        var folders = await connector.GetFoldersAsync(false, CancellationToken.None);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(folder.FullName, Is.EqualTo(path));
            Assert.That(folders.Select(otherFolder => otherFolder.FullName), Does.Contain(path));
            Assert.That(mailbox.SubscribedFolders, Is.EqualTo(new[] { nameOnServer }), "Many mail programs show only the folders somebody subscribed to.");
        }
    }

    [Test]
    public async Task AServerWithoutSubscriptionsCreatesAFolderAllTheSame()
    {
        var mailbox = new ScriptedMailbox(BASIC_CAPABILITIES) { RefusesSubscriptions = true };
        AddFolders(mailbox);

        await using var connector = await ConnectAsync(mailbox.CreateServer());
        var folder = await connector.CreateFolderAsync("Archiv", "Quotes", CancellationToken.None);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(folder.FullName, Is.EqualTo("Archiv/Quotes"));
            Assert.That(mailbox.SubscribedFolders, Is.Empty);
        }
    }

    [Test]
    public async Task AFolderWhichExistsAlreadyCountsAsCreated()
    {
        var mailbox = new ScriptedMailbox(BASIC_CAPABILITIES);
        AddFolders(mailbox);

        await using var connector = await ConnectAsync(mailbox.CreateServer());
        var folder = await connector.CreateFolderAsync(string.Empty, "Archiv", CancellationToken.None);

        Assert.That(folder.FullName, Is.EqualTo("Archiv"), "So whoever must not take over such a folder has to look for it first.");
    }

    [TestCase("Archiv", "Ablage 2026", "RENAME Archiv \"Ablage 2026\"", new[] { "Ablage 2026", "Ablage 2026/Pr&APw-fung", "INBOX" })]
    [TestCase("Archiv", "日本", "RENAME Archiv &ZeVnLA-", new[] { "&ZeVnLA-", "&ZeVnLA-/Pr&APw-fung", "INBOX" })]
    [TestCase("Archiv/Prüfung", "Pru\u0308fungen", "RENAME Archiv/Pr&APw-fung Archiv/Pru&Awg-fungen", new[] { "Archiv", "Archiv/Pru&Awg-fungen", "INBOX" })]
    public async Task ARenamedFolderStaysWhereItIsWithEverythingInside(string folderPath, string newName, string command, string[] folderNames)
    {
        var mailbox = new ScriptedMailbox(BASIC_CAPABILITIES);
        var folders = AddFolders(mailbox);
        mailbox.AddFolder("Archiv/Pr&APw-fung").Add("grades");

        var server = mailbox.CreateServer();
        await using var connector = await ConnectAsync(server);
        await connector.OpenFolderAsync(folderPath, CancellationToken.None);
        await connector.RenameFolderAsync(folderPath, newName, CancellationToken.None);
        var listedFolders = await connector.GetFoldersAsync(false, CancellationToken.None);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(server.Commands, Does.Contain(command));
            Assert.That(mailbox.Folders.Select(folder => folder.Name).Order(StringComparer.Ordinal), Is.EqualTo(folderNames));
            Assert.That(listedFolders, Has.Count.EqualTo(3), "The client no longer knows the old names.");
            Assert.That(Names(folders.Archive), Is.EqualTo(new[] { "minutes" }));
        }
    }

    [Test]
    public async Task TheInboxKeepsItsName()
    {
        var mailbox = new ScriptedMailbox(BASIC_CAPABILITIES);
        AddFolders(mailbox);

        var server = mailbox.CreateServer();
        await using var connector = await ConnectAsync(server);

        using (Assert.EnterMultipleScope())
        {
            await Assert.ThatAsync(() => connector.RenameFolderAsync("INBOX", "Eingang", CancellationToken.None), Throws.ArgumentException);
            await Assert.ThatAsync(() => connector.RenameFolderAsync("Archiv", "2026/Ablage", CancellationToken.None), Throws.ArgumentException, "That would move the folder into another one.");
            await Assert.ThatAsync(() => connector.RenameFolderAsync("Ablage", "Archiv 2026", CancellationToken.None), Throws.InstanceOf<MailboxConnectionException>());
            Assert.That(server.Commands.Where(command => command.StartsWith("RENAME", StringComparison.Ordinal)), Is.Empty);
        }
    }

    [TestCase(BASIC_CAPABILITIES)]
    [TestCase(BASIC_CAPABILITIES + " LIST-EXTENDED")]
    public async Task OtherMailProgramsShowARenamedFolderAsBefore(string capabilities)
    {
        var mailbox = new ScriptedMailbox(capabilities);
        AddFolders(mailbox);
        mailbox.AddFolder("Archiv/Pr&APw-fung");
        mailbox.AddFolder("Archiv/Alt");
        mailbox.AddFolder("Archiv 2025");
        foreach (var name in new[] { "INBOX", "Archiv", "Archiv/Pr&APw-fung", "Archiv 2025" })
            mailbox.Subscribe(name);

        await using var connector = await ConnectAsync(mailbox.CreateServer());
        await connector.GetFoldersAsync(false, CancellationToken.None);
        await connector.RenameFolderAsync("Archiv", "Ablage", CancellationToken.None);
        await connector.RenameSubscriptionsAsync(new("Archiv", "Ablage", '/'), CancellationToken.None);

        Assert.That(mailbox.SubscribedFolders, Is.EquivalentTo(new[] { "INBOX", "Ablage", "Ablage/Pr&APw-fung", "Archiv 2025" }), "A folder nobody subscribed to stays hidden.");
    }

    [Test]
    public async Task AServerWithoutSubscriptionsRenamesAFolderAllTheSame()
    {
        var mailbox = new ScriptedMailbox(BASIC_CAPABILITIES) { RefusesSubscriptions = true };
        AddFolders(mailbox);
        mailbox.Subscribe("Archiv");

        await using var connector = await ConnectAsync(mailbox.CreateServer());
        await connector.RenameFolderAsync("Archiv", "Ablage", CancellationToken.None);
        await connector.RenameSubscriptionsAsync(new("Archiv", "Ablage", '/'), CancellationToken.None);

        Assert.That(mailbox.SubscribedFolders, Is.EqualTo(new[] { "Archiv" }), "Nobody takes a subscription away without giving the new one.");
    }

    private static TestFolders AddFolders(ScriptedMailbox mailbox)
    {
        var inbox = mailbox.AddFolder("INBOX");
        inbox.Add("offer", @"\Flagged");
        inbox.Add("report");
        inbox.Add("schedule");

        var archive = mailbox.AddFolder("Archiv");
        archive.UidValidity = 9;
        archive.Add("minutes");
        return new(inbox, archive);
    }

    private static IEnumerable<string> Names(ScriptedMailFolder folder) => folder.Mails.Select(mail => mail.Name);

    private static async Task<ImapMailboxConnector> ConnectAsync(ScriptedImapServer server)
    {
        var connector = new ImapMailboxConnector(new MailServerCapabilitiesLog(NullLogger.Instance), await server.ConnectAsync());
        await connector.ConnectAsync(MAILBOX, "correct horse battery staple", MailServerPolicy.ANY_SERVER, CancellationToken.None);
        server.ForgetCommands();
        return connector;
    }
}