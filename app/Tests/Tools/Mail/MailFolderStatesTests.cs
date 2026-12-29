using AIStudio.Settings.DataModel;
using AIStudio.Tools.Mail;

using Microsoft.Extensions.Logging.Abstractions;

namespace AIStudio.Tests.Tools.Mail;

/// <summary>
/// Checks how a mail server is asked which folders there are, and how each of them stands.
/// </summary>
/// <remarks>
/// A sync leaves out every folder which stands as it did after the last one, so a state which is
/// wrong would hide new mails. Where the server does not tell a value, it has to be missing rather
/// than zero.
/// </remarks>
[TestFixture]
public sealed class MailFolderStatesTests
{
    private const string BASIC_CAPABILITIES = "IMAP4rev1 SASL-IR AUTH=PLAIN NAMESPACE";

    private static readonly DataSourceMailbox MAILBOX = new()
    {
        Id = "2c5e8f1a-7b3d-4e9c-8a6f-1d2b3c4d5e6f",
        Host = "imap.example.org",
        Username = "erika.musterfrau@example.org",
    };

    [Test]
    public async Task OneCommandTellsHowEveryFolderStands()
    {
        var server = new ScriptedImapServer($"{BASIC_CAPABILITIES} LIST-EXTENDED LIST-STATUS CONDSTORE");
        server.Answer("LIST \"\" \"*\"",
            """* LIST (\HasNoChildren) "/" "INBOX" """,
            """* STATUS "INBOX" (UIDVALIDITY 7 UIDNEXT 4392 HIGHESTMODSEQ 715194045007 MESSAGES 231 UNSEEN 12)""",
            """* LIST (\HasNoChildren) "/" "Entw&APw-rfe" """,
            """* STATUS "Entw&APw-rfe" (UIDVALIDITY 8 UIDNEXT 1 HIGHESTMODSEQ 1 MESSAGES 0 UNSEEN 0)""",
            """* LIST (\HasNoChildren) "/" "Stra&AN8-e" """,
            """* STATUS "Stra&AN8-e" (UIDVALIDITY 9 UIDNEXT 3 HIGHESTMODSEQ 5 MESSAGES 2 UNSEEN 1)""",
            """* LIST (\HasNoChildren) "/" "G&AUIA8w-wny" """,
            """* STATUS "G&AUIA8w-wny" (UIDVALIDITY 10 UIDNEXT 20 HIGHESTMODSEQ 21 MESSAGES 19 UNSEEN 0)""",
            """* LIST (\HasNoChildren) "/" "&ZeVnLA-" """,
            """* STATUS "&ZeVnLA-" (UIDVALIDITY 11 UIDNEXT 30 HIGHESTMODSEQ 31 MESSAGES 29 UNSEEN 4)""");

        await using var connector = await ConnectAsync(server);
        var folders = (await connector.GetFoldersAsync(true, CancellationToken.None)).ToDictionary(folder => folder.FullName, folder => folder.State);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(folders, Has.Count.EqualTo(5));
            Assert.That(folders["INBOX"], Is.EqualTo(new MailFolderState(7, 4392, 715194045007, 231, 12)));
            Assert.That(folders["Entwürfe"], Is.EqualTo(new MailFolderState(8, 1, 1, 0, 0)));
            Assert.That(folders["Straße"], Is.EqualTo(new MailFolderState(9, 3, 5, 2, 1)));
            Assert.That(folders["Główny"], Is.EqualTo(new MailFolderState(10, 20, 21, 19, 0)));
            Assert.That(folders["日本"], Is.EqualTo(new MailFolderState(11, 30, 31, 29, 4)));
            Assert.That(server.Commands, Has.Count.EqualTo(1), "The point of LIST-STATUS is that no folder has to be asked about on its own.");
        }
    }

    [Test]
    public async Task AServerWithoutTheExtensionIsNotAskedAboutEachFolder()
    {
        var server = new ScriptedImapServer(BASIC_CAPABILITIES);
        server.Answer("LIST \"\" \"*\"",
            """* LIST (\HasNoChildren) "/" "INBOX" """,
            """* LIST (\Noselect \HasChildren) "/" "Projekte" """);

        await using var connector = await ConnectAsync(server);
        var folders = await connector.GetFoldersAsync(true, CancellationToken.None);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(folders.Select(folder => folder.FullName), Is.EqualTo(new[] { "INBOX", "Projekte" }));
            Assert.That(folders.Select(folder => folder.State), Is.All.Null);
            Assert.That(server.Commands, Is.EqualTo(new[] { "LIST \"\" \"*\"" }), "A server refuses STATUS for a folder which holds no mails, and the whole list would fail with it.");
        }
    }

    [Test]
    public async Task AnOldStateIsNeverTakenForTheCurrentOne()
    {
        var server = new ScriptedImapServer(BASIC_CAPABILITIES);
        server.Answer("LIST \"\" \"*\"", """* LIST (\HasNoChildren) "/" "INBOX" """);
        server.Answer("STATUS INBOX", "* STATUS INBOX (UIDVALIDITY 7 UIDNEXT 12 MESSAGES 11 UNSEEN 3)");

        await using var connector = await ConnectAsync(server);
        await connector.GetFoldersAsync(true, CancellationToken.None);
        var state = await connector.GetFolderStateAsync("INBOX", CancellationToken.None);
        var folders = await connector.GetFoldersAsync(true, CancellationToken.None);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(state, Is.EqualTo(new MailFolderState(7, 12, null, 11, 3)));
            Assert.That(folders.Single().State, Is.Null, "The list says nothing about the folder, and the client remembers what it learned before.");
        }
    }

    [Test]
    public async Task TheDialogListsTheFoldersWithoutTheirStates()
    {
        var server = new ScriptedImapServer($"{BASIC_CAPABILITIES} LIST-EXTENDED LIST-STATUS");
        server.Answer("LIST \"\" \"*\"", """* LIST (\HasNoChildren) "/" "INBOX" """);

        await using var connector = await ConnectAsync(server);
        var folders = await connector.GetFoldersAsync(false, CancellationToken.None);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(folders.Single().State, Is.Null);
            Assert.That(server.Commands.Single(), Does.Not.Contain("STATUS"));
        }
    }

    [Test]
    public async Task AServerWhichRefusesTheStatesStillListsItsFolders()
    {
        var server = new ScriptedImapServer($"{BASIC_CAPABILITIES} LIST-EXTENDED LIST-STATUS");
        server.Answer("LIST \"\" \"*\"", """* LIST (\HasNoChildren) "/" "INBOX" """);
        server.Answer("LIST \"\" \"*\" RETURN (SUBSCRIBED CHILDREN STATUS", "BAD Unknown return option");

        await using var connector = await ConnectAsync(server);
        var folders = await connector.GetFoldersAsync(true, CancellationToken.None);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(folders.Select(folder => folder.FullName), Is.EqualTo(new[] { "INBOX" }), "Before the states were asked for, this mailbox could be synced, and it has to stay that way.");
            Assert.That(folders.Single().State, Is.Null);
        }
    }

    [Test]
    public async Task WhatTheServerDoesNotTellIsMissing()
    {
        var server = new ScriptedImapServer($"{BASIC_CAPABILITIES} LIST-EXTENDED LIST-STATUS");
        server.Answer("LIST \"\" \"*\"",
            """* LIST (\HasNoChildren) "/" "INBOX" """,
            """* STATUS "INBOX" (UIDVALIDITY 7 MESSAGES 231 UNSEEN 12)""",
            """* LIST (\HasNoChildren) "/" "New" """,
            """* STATUS "New" (UIDVALIDITY 8 UIDNEXT 0 MESSAGES 0 UNSEEN 0)""",
            """* LIST (\HasNoChildren) "/" "Silent" """);

        await using var connector = await ConnectAsync(server);
        var folders = (await connector.GetFoldersAsync(true, CancellationToken.None)).ToDictionary(folder => folder.FullName, folder => folder.State);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(folders["INBOX"], Is.EqualTo(new MailFolderState(7, null, null, 231, 12)));
            Assert.That(folders["New"]?.UidNext, Is.Null, "Some servers say 0 for a folder nobody ever opened, which is no UID.");
            Assert.That(folders["Silent"], Is.Null, "A server may leave out a folder it cannot tell about.");
        }
    }

    [Test]
    public async Task AFolderTheServerDoesNotAnswerAboutFails()
    {
        var server = new ScriptedImapServer(BASIC_CAPABILITIES);
        server.Answer("LIST \"\" \"*\"", """* LIST (\HasNoChildren) "/" "INBOX" """);
        server.Answer("STATUS INBOX", "NO Not now");

        await using var connector = await ConnectAsync(server);
        await connector.GetFoldersAsync(true, CancellationToken.None);
        var exception = await Assert.ThrowsAsync<MailboxConnectionException>(() => connector.GetFolderStateAsync("INBOX", CancellationToken.None));

        Assert.That(exception?.Failure, Is.EqualTo(MailboxConnectionFailure.SERVER_ERROR));
    }

    /// <summary>
    /// Signs a connector in to the server, whose commands then start with what the test is about.
    /// </summary>
    private static async Task<ImapMailboxConnector> ConnectAsync(ScriptedImapServer server)
    {
        var connector = new ImapMailboxConnector(new MailServerCapabilitiesLog(NullLogger.Instance), await server.ConnectAsync());
        await connector.ConnectAsync(MAILBOX, "correct horse battery staple", MailServerPolicy.ANY_SERVER, CancellationToken.None);
        server.ForgetCommands();
        return connector;
    }
}