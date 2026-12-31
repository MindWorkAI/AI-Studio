using AIStudio.Settings.DataModel;
using AIStudio.Tools.Mail;

using MailKit.Net.Imap;

using Microsoft.Extensions.Logging;

namespace AIStudio.Tests.Tools.Mail;

/// <summary>
/// Checks what the log says about the abilities of a mail server.
/// </summary>
/// <remarks>
/// The line is what the support asks a user for when a mailbox is synced slowly or not at all, so it
/// has to be there, a failed sign-in included, without coming again with every sync. The names in it
/// come from the server, and the log must stay free of whatever else a server writes.
/// </remarks>
[TestFixture]
public sealed class MailServerCapabilitiesTests
{
    private const string MAILBOX_ID = "2c5e8f1a-7b3d-4e9c-8a6f-1d2b3c4d5e6f";

    private const string USERNAME = "erika.musterfrau@example.org";

    private const string PASSWORD = "correct horse battery staple";

    private static readonly DataSourceMailbox MAILBOX = new()
    {
        Id = MAILBOX_ID,
        Host = "imap.example.org",
        Username = USERNAME,
    };

    [Test]
    public async Task AConnectionLogsWhatTheServerOffersAfterTheSignIn()
    {
        var server = new ScriptedImapServer("IMAP4rev1 SASL-IR AUTH=PLAIN IDLE", "IMAP4rev1 SASL-IR AUTH=PLAIN IDLE NAMESPACE UNSELECT LIST-STATUS LIST-EXTENDED X-SOMETHING-NEW");
        var log = new LogRecorder();

        await using var connector = new ImapMailboxConnector(new MailServerCapabilitiesLog(log), await server.ConnectAsync());
        await connector.ConnectAsync(MAILBOX, PASSWORD, MailServerPolicy.ANY_SERVER, CancellationToken.None);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(log.Entries, Has.Count.EqualTo(1));
            Assert.That(log.Entries[0].Level, Is.EqualTo(LogLevel.Information), "A release writes nothing below Info, and the support needs the line from users.");
            Assert.That(log.Entries[0].Message, Is.EqualTo(
                $"The mail server of mailbox '{MAILBOX_ID}' can: tell in a single answer which folders changed (LIST-STATUS); announce changes in one folder right away (IDLE), so new and deleted mails in the inbox usually arrive in AI Studio within seconds. "
                + "It cannot: tell which mails got or lost a star since the last sync (CONDSTORE), so such a change may take about an hour to arrive in AI Studio; announce changes in all folders right away (NOTIFY); move single mails without touching any other one (UIDPLUS), so AI Studio moves no mails on this server; move mails in a single step (MOVE). "
                + "All its capabilities after the sign-in: AUTH=PLAIN, IDLE, IMAP4rev1, LIST-EXTENDED, LIST-STATUS, NAMESPACE, SASL-IR, UNSELECT, X-SOMETHING-NEW."));
        }
    }

    [Test]
    public async Task ARefusedSignInLogsWhatTheServerOfferedBefore()
    {
        var server = new ScriptedImapServer("IMAP4rev1 SASL-IR AUTH=NTLM AUTH=PLAIN");
        server.Answer("AUTHENTICATE PLAIN", $"NO [AUTHENTICATIONFAILED] {USERNAME} is not allowed to sign in");
        var log = new LogRecorder();

        await using var connector = new ImapMailboxConnector(new MailServerCapabilitiesLog(log), await server.ConnectAsync());
        var exception = await Assert.ThrowsAsync<MailboxConnectionException>(() => connector.ConnectAsync(MAILBOX, PASSWORD, MailServerPolicy.ANY_SERVER, CancellationToken.None));

        using (Assert.EnterMultipleScope())
        {
            Assert.That(exception?.Failure, Is.EqualTo(MailboxConnectionFailure.AUTHENTICATION_FAILED));
            Assert.That(server.Commands.Count(command => command.StartsWith("AUTHENTICATE", StringComparison.Ordinal) || command.StartsWith("LOGIN", StringComparison.Ordinal)), Is.EqualTo(1), "Every further attempt brings the account closer to being locked.");
            Assert.That(log.Entries, Has.Count.EqualTo(1));
            Assert.That(log.Entries[0].Message, Does.Contain("did not succeed. The server says that it accepts a username and a password.").And.Contain("AUTH=NTLM, AUTH=PLAIN"));
            Assert.That(log.Entries[0].Message, Does.Not.Contain("cannot"), "Many servers name most of their abilities only after the sign-in.");
            Assert.That(log.Entries[0].Message, Does.Not.Contain("erika").IgnoreCase, "The answer of a server may name the user.");
        }
    }

    [Test]
    public async Task AServerWithoutAWayToSignInLogsWhatItOffers()
    {
        var server = new ScriptedImapServer("IMAP4rev1 AUTH=NTLM AUTH=GSSAPI LOGINDISABLED");
        var log = new LogRecorder();

        await using var connector = new ImapMailboxConnector(new MailServerCapabilitiesLog(log), await server.ConnectAsync());
        var exception = await Assert.ThrowsAsync<MailboxConnectionException>(() => connector.ConnectAsync(MAILBOX, PASSWORD, MailServerPolicy.ANY_SERVER, CancellationToken.None));

        using (Assert.EnterMultipleScope())
        {
            Assert.That(exception?.Failure, Is.EqualTo(MailboxConnectionFailure.SERVER_ERROR));
            Assert.That(server.Commands, Is.Empty, "Nothing is sent to a server which takes no password.");
            Assert.That(log.Entries, Has.Count.EqualTo(1));
            Assert.That(log.Entries[0].Message, Does.Contain("accepts no username and password, only other ways to sign in"));
            Assert.That(log.Entries[0].Message, Does.Contain("AUTH=GSSAPI, AUTH=NTLM, IMAP4rev1, LOGINDISABLED"), "This list is the reason why the sign-in is impossible.");
        }
    }

    [Test]
    public async Task TheLineComesAgainOnlyWhenThereIsSomethingNewOrTheUserAsks()
    {
        const string OTHER_MAILBOX_ID = "7b1d9c3e-5f2a-4d8b-9e6c-3a4b5c6d7e8f";
        const string CAPABILITIES = "IMAP4rev1 SASL-IR AUTH=PLAIN NAMESPACE";

        var log = new LogRecorder();
        var capabilitiesLog = new MailServerCapabilitiesLog(log);

        await ConnectAsync(MAILBOX, CAPABILITIES);
        await ConnectAsync(MAILBOX, CAPABILITIES);
        var linesAfterTheSecondConnection = log.Entries.Count;

        await ConnectAsync(MAILBOX with { Id = OTHER_MAILBOX_ID }, CAPABILITIES);
        var linesAfterAnotherMailbox = log.Entries.Count;

        await ConnectAsync(MAILBOX, $"{CAPABILITIES} IDLE");
        var linesAfterAnUpdateOfTheServer = log.Entries.Count;

        capabilitiesLog.Repeat(MAILBOX_ID);
        await ConnectAsync(MAILBOX, $"{CAPABILITIES} IDLE");
        await ConnectAsync(MAILBOX, $"{CAPABILITIES} IDLE");

        using (Assert.EnterMultipleScope())
        {
            Assert.That(linesAfterTheSecondConnection, Is.EqualTo(1), "A mailbox connects several times an hour.");
            Assert.That(linesAfterAnotherMailbox, Is.EqualTo(2));
            Assert.That(linesAfterAnUpdateOfTheServer, Is.EqualTo(3));
            Assert.That(log.Entries, Has.Count.EqualTo(4), "The user asked once, so the line came once more.");
        }

        return;

        async Task ConnectAsync(DataSourceMailbox mailbox, string capabilities)
        {
            await using var connector = new ImapMailboxConnector(capabilitiesLog, await new ScriptedImapServer(capabilities).ConnectAsync());
            await connector.ConnectAsync(mailbox, PASSWORD, MailServerPolicy.ANY_SERVER, CancellationToken.None);
        }
    }

    /// <remarks>
    /// The first line says no more than whether the server takes a password.
    /// </remarks>
    [Test]
    public async Task ASignInWhichWorksAfterARefusedOneLogsWhatTheServerCanDo()
    {
        const string CAPABILITIES = "IMAP4rev1 SASL-IR AUTH=PLAIN NAMESPACE";

        var log = new LogRecorder();
        var capabilitiesLog = new MailServerCapabilitiesLog(log);

        var refusingServer = new ScriptedImapServer(CAPABILITIES);
        refusingServer.Answer("AUTHENTICATE PLAIN", "NO [AUTHENTICATIONFAILED] Refused");
        await using var refusedConnector = new ImapMailboxConnector(capabilitiesLog, await refusingServer.ConnectAsync());
        await Assert.ThrowsAsync<MailboxConnectionException>(() => refusedConnector.ConnectAsync(MAILBOX, PASSWORD, MailServerPolicy.ANY_SERVER, CancellationToken.None));

        await using var connector = new ImapMailboxConnector(capabilitiesLog, await new ScriptedImapServer(CAPABILITIES).ConnectAsync());
        await connector.ConnectAsync(MAILBOX, PASSWORD, MailServerPolicy.ANY_SERVER, CancellationToken.None);

        Assert.That(log.Entries.Select(entry => entry.Message), Is.EqualTo(new[] { "did not succeed", "cannot: " }).Using<string>((message, part) => message.Contains(part, StringComparison.Ordinal)));
    }

    [TestCase("", true, Description = "Every server knows the LOGIN command unless it says otherwise.")]
    [TestCase("AUTH=PLAIN", true)]
    [TestCase("auth=plain LOGINDISABLED", true, Description = "Such a server refuses only the LOGIN command.")]
    [TestCase("LOGINDISABLED AUTH=XOAUTH2", false)]
    public async Task AServerSaysWhetherItTakesAPassword(string capabilities, bool acceptsPassword)
    {
        using var client = await new ScriptedImapServer($"IMAP4rev1 {capabilities}".TrimEnd()).ConnectAsync();
        Assert.That(MailServerCapabilities.Read(client.Capabilities).AcceptsPassword, Is.EqualTo(acceptsPassword));
    }

    /// <remarks>
    /// Whoever reads the log knows a star, a folder, and an hour, but none of the names in parentheses.
    /// </remarks>
    [Test]
    public void TheExplanationNamesOnlyWhatThereIsToSay()
    {
        var everything = MailServerCapabilities.Read(new ImapCapabilities([ImapCapability.Idle, ImapCapability.Notify, ImapCapability.CondStore, ImapCapability.ListStatus, ImapCapability.UidPlus, ImapCapability.Move], [])).Explanation;
        var nothing = MailServerCapabilities.Read(new ImapCapabilities([])).Explanation;
        var copying = MailServerCapabilities.Read(new ImapCapabilities([ImapCapability.UidPlus], [])).Explanation;

        using (Assert.EnterMultipleScope())
        {
            Assert.That(everything, Does.StartWith("can: ").And.Not.Contain("cannot"));
            Assert.That(nothing, Does.StartWith("cannot: ").And.Contain("so AI Studio asks about each folder in turn"));
            foreach (var name in new[] { "IDLE", "NOTIFY", "CONDSTORE", "LIST-STATUS", "UIDPLUS", "MOVE" })
            {
                Assert.That(everything, Does.Contain($"({name})"), "The name is what an administrator looks for.");
                Assert.That(nothing, Does.Contain($"({name})"));
            }

            Assert.That(nothing, Does.Contain("so AI Studio moves no mails on this server").And.Not.Contain("copies them"));
            Assert.That(copying, Does.Contain("so AI Studio copies them into the other folder first").And.Not.Contain("moves no mails"));
        }
    }

    [Test]
    public void NamesWhichLookLikeNoCapabilityAreOnlyCounted()
    {
        var capabilities = MailServerCapabilities.Read(new ImapCapabilities([ImapCapability.Idle],
        [
            "IDLE",
            "idle",
            "LITERAL+",
            "I18NLEVEL=1",
            "X_VENDOR",
            "X-HOST=imap.example.org",
            "IMAPSIEVE=sieve://sieve.example.org:4190",
            "X-USER=erika@example.org",
            "X-LINE\r\n2026-12-29 forged entry",
            "X-GRÜẞE",
            new string('X', MailServerCapabilities.MAX_NAME_LENGTH + 1),
        ]));

        using (Assert.EnterMultipleScope())
        {
            Assert.That(capabilities.SupportsIdle, Is.True);
            Assert.That(capabilities.Names, Is.EqualTo(new[] { "I18NLEVEL=1", "IDLE", "LITERAL+", "X_VENDOR" }));
            Assert.That(capabilities.OmittedNames, Is.EqualTo(6));
            Assert.That(capabilities.NamesText, Is.EqualTo("I18NLEVEL=1, IDLE, LITERAL+, X_VENDOR (and 6 not shown)"));
        }
    }

    [Test]
    public void AServerCannotFillTheLog()
    {
        var names = Enumerable.Range(0, 5_000).Select(number => $"X-{number}");
        var capabilities = MailServerCapabilities.Read(new ImapCapabilities([], names));

        using (Assert.EnterMultipleScope())
        {
            Assert.That(capabilities.Names, Has.Count.EqualTo(MailServerCapabilities.MAX_NAMES));
            Assert.That(capabilities.OmittedNames, Is.EqualTo(5_000 - MailServerCapabilities.MAX_NAMES));
        }
    }

    [Test]
    public void AServerWhichNamesNothingIsSaidToOfferNothing()
    {
        Assert.That(MailServerCapabilities.Read(new ImapCapabilities([])).NamesText, Is.EqualTo("none"));
    }
}