using AIStudio.Settings.DataModel;
using AIStudio.Tools.Mail;

using Microsoft.Extensions.Logging.Abstractions;

namespace AIStudio.Tests.Tools.Mail;

/// <summary>
/// Checks how a connection waits for changes in a folder, with servers which announce them as they should, and with others.
/// </summary>
/// <remarks>
/// AI Studio waits like this all day long, on one connection per mailbox. A wait which never ends would
/// leave the mailbox without new mails until the next start, and so would a change nobody hears of.
/// </remarks>
[TestFixture]
public sealed class MailFolderWaitTests
{
    private const string BASIC_CAPABILITIES = "IMAP4rev1 SASL-IR AUTH=PLAIN NAMESPACE";

    private const string CAPABILITIES = $"{BASIC_CAPABILITIES} IDLE UNSELECT";

    private static readonly TimeSpan LONG = TimeSpan.FromMinutes(4);

    private static readonly TimeSpan SHORT = TimeSpan.FromMilliseconds(100);

    private static readonly MailFolderState KNOWN_STATE = new(7, 3, null, 2, 0);

    private static readonly DataSourceMailbox MAILBOX = new()
    {
        Id = "2c5e8f1a-7b3d-4e9c-8a6f-1d2b3c4d5e6f",
        Host = "imap.example.org",
        Username = "erika.musterfrau@example.org",
    };

    [TestCase("* 3 EXISTS", Description = "A new mail.")]
    [TestCase("* 1 EXPUNGE", Description = "A mail which was deleted or moved.")]
    [TestCase(@"* 2 FETCH (FLAGS (\Seen \Flagged))", Description = "A mail which got a star.")]
    public async Task AnAnnouncementEndsTheWait(string announcement)
    {
        var server = CreateServer(CAPABILITIES);
        await using var connector = await ConnectAsync(server);

        var waiting = connector.WaitForChangesAsync("INBOX", KNOWN_STATE, LONG, CancellationToken.None);
        await ScriptedImapServer.WaitUntilAsync(() => server.IsIdle, "the client waits for announcements");
        server.Announce(announcement);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(await waiting, Is.True);
            Assert.That(server.Commands, Is.EqualTo(new[] { "EXAMINE INBOX", "IDLE", "UNSELECT" }), "The folder is opened read-only, and closed without deleting anything.");
        }
    }

    [Test]
    public async Task WithoutAnAnnouncementTheTimeIsUp()
    {
        var server = CreateServer(CAPABILITIES);
        await using var connector = await ConnectAsync(server);

        var hasChanged = await connector.WaitForChangesAsync("INBOX", KNOWN_STATE, SHORT, CancellationToken.None);
        var hasChangedLater = await connector.WaitForChangesAsync("INBOX", KNOWN_STATE, SHORT, CancellationToken.None);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(hasChanged, Is.False);
            Assert.That(hasChangedLater, Is.False);
            Assert.That(server.Commands.Count(command => command is "IDLE"), Is.EqualTo(2), "The connection can be used on after a wait.");
        }
    }

    [Test]
    public async Task WhoNeedsTheConnectionEndsTheWait()
    {
        var server = CreateServer(CAPABILITIES);
        server.Answer("STATUS INBOX", "* STATUS INBOX (UIDVALIDITY 7 UIDNEXT 3 MESSAGES 2 UNSEEN 0)");
        await using var connector = await ConnectAsync(server);
        using var stopSource = new CancellationTokenSource();

        var waiting = connector.WaitForChangesAsync("INBOX", KNOWN_STATE, LONG, stopSource.Token);
        await ScriptedImapServer.WaitUntilAsync(() => server.IsIdle, "the client waits for announcements");
        await stopSource.CancelAsync();

        using (Assert.EnterMultipleScope())
        {
            Assert.That(await waiting, Is.False);
            Assert.That(await connector.GetFolderStateAsync("INBOX", CancellationToken.None), Is.EqualTo(KNOWN_STATE), "The connection goes on with whatever its new owner asks.");
        }
    }

    /// <remarks>
    /// Microsoft 365 does so at times. The wait itself then looks like one without changes, so only the
    /// state of the folder tells, which the caller asks for after every wait.
    /// </remarks>
    [Test]
    public async Task ALateAnnouncementShowsInTheStateOfTheFolder()
    {
        var server = CreateServer(CAPABILITIES);
        server.Answer("STATUS INBOX", "* STATUS INBOX (UIDVALIDITY 7 UIDNEXT 4 MESSAGES 3 UNSEEN 1)");
        server.AnnounceAfterTheWait("* 3 EXISTS");
        await using var connector = await ConnectAsync(server);

        await connector.WaitForChangesAsync("INBOX", KNOWN_STATE, SHORT, CancellationToken.None);
        var state = await connector.GetFolderStateAsync("INBOX", CancellationToken.None);

        Assert.That(state, Is.EqualTo(new MailFolderState(7, 4, null, 3, 1)));
    }

    /// <remarks>
    /// Nobody announces a mail which arrives while the client does something else.
    /// </remarks>
    [TestCase(3, 4, true, Description = "A mail arrived.")]
    [TestCase(1, 3, true, Description = "A mail is gone.")]
    [TestCase(2, 4, true, Description = "One arrived, and another one is gone.")]
    [TestCase(2, 3, false)]
    public async Task WhatChangedBetweenTwoWaitsIsNoticedAtOnce(int messageCount, int uidNext, bool isNoticed)
    {
        var server = CreateServer(CAPABILITIES, messageCount, uidNext);
        await using var connector = await ConnectAsync(server);

        var hasChanged = await connector.WaitForChangesAsync("INBOX", KNOWN_STATE, SHORT, CancellationToken.None);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(hasChanged, Is.EqualTo(isNoticed));
            Assert.That(server.Commands.Contains("IDLE"), Is.EqualTo(!isNoticed));
        }
    }

    [Test]
    public async Task AServerWhichAnnouncesNothingIsAsked()
    {
        var server = CreateServer(BASIC_CAPABILITIES);
        server.Answer("NOOP", "* 3 EXISTS");
        await using var connector = await ConnectAsync(server);

        var hasChanged = await connector.WaitForChangesAsync("INBOX", KNOWN_STATE, LONG, CancellationToken.None);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(hasChanged, Is.True);
            Assert.That(server.Commands, Is.EqualTo(new[] { "EXAMINE INBOX", "NOOP" }), "Without UNSELECT, only CLOSE would be left, which deletes mails.");
        }
    }

    /// <remarks>
    /// Without a limit of its own, the wait would never end, and nobody would sync the mailbox anymore.
    /// </remarks>
    [Test]
    public async Task AServerWhichIgnoresTheEndOfTheWaitLosesTheConnection()
    {
        var server = CreateServer(CAPABILITIES);
        server.AnswersDone = false;
        await using var connector = await ConnectAsync(server);

        var exception = await Assert.ThrowsAsync<MailboxConnectionException>(() => connector.WaitForChangesAsync("INBOX", KNOWN_STATE, SHORT, CancellationToken.None));

        using (Assert.EnterMultipleScope())
        {
            Assert.That(exception?.Failure, Is.EqualTo(MailboxConnectionFailure.NETWORK_UNAVAILABLE));
            Assert.That(server.IsClosed, Is.True);
        }
    }

    [Test]
    public async Task AConnectionWhichBreaksEndsTheWait()
    {
        var server = CreateServer(CAPABILITIES);
        await using var connector = await ConnectAsync(server);

        var waiting = connector.WaitForChangesAsync("INBOX", KNOWN_STATE, LONG, CancellationToken.None);
        await ScriptedImapServer.WaitUntilAsync(() => server.IsIdle, "the client waits for announcements");
        server.Break();

        await Assert.ThrowsAsync<MailboxConnectionException>(() => waiting);
        var exception = await Assert.ThrowsAsync<MailboxConnectionException>(() => connector.WaitForChangesAsync("INBOX", KNOWN_STATE, LONG, CancellationToken.None));
        Assert.That(exception?.Failure, Is.EqualTo(MailboxConnectionFailure.NETWORK_UNAVAILABLE), "The connection is gone, which is no mistake of the caller.");
    }

    private static ScriptedImapServer CreateServer(string capabilities, int messageCount = 2, int uidNext = 3)
    {
        var server = new ScriptedImapServer(capabilities);
        server.Answer("EXAMINE INBOX",
            @"* FLAGS (\Answered \Flagged \Deleted \Seen \Draft)",
            $"* {messageCount} EXISTS",
            "* 0 RECENT",
            "* OK [UIDVALIDITY 7] UIDs valid",
            $"* OK [UIDNEXT {uidNext}] Predicted next UID",
            "OK [READ-ONLY] Done");

        return server;
    }

    private static async Task<ImapMailboxConnector> ConnectAsync(ScriptedImapServer server)
    {
        var connector = new ImapMailboxConnector(new MailServerCapabilitiesLog(NullLogger.Instance), await server.ConnectAsync()) { AnswerLimit = SHORT };
        await connector.ConnectAsync(MAILBOX, "correct horse battery staple", MailServerPolicy.ANY_SERVER, CancellationToken.None);
        server.ForgetCommands();
        return connector;
    }
}