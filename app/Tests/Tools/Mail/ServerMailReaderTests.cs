using AIStudio.Tools.Databases.IndexStore;
using AIStudio.Tools.Mail;
using AIStudio.Tools.Services;
using AIStudio.Tools.Services.Indexing;

using MimeKit;

namespace AIStudio.Tests.Tools.Mail;

/// <summary>
/// Checks that a mail is read from its server only when it surely is the mail of the index, and that reading changes nothing there.
/// </summary>
[TestFixture]
public sealed class ServerMailReaderTests
{
    private const string FIXTURE = "images-and-attachments.eml";

    [Test]
    public async Task AMailIsReadWithoutTouchingIt()
    {
        await using var sync = await CreateSyncedAsync(MailFixtures.Load(FIXTURE));
        var storedMail = await sync.GetStoredMailAsync(GetSubject(FIXTURE));
        sync.Server.ForgetCommands();

        var mail = await ReadAsync(sync, storedMail);
        var commands = sync.Server.Commands;
        using (Assert.EnterMultipleScope())
        {
            Assert.That(mail?.TextParts?.HtmlBody, Does.Contain("Der Bericht für das dritte Quartal liegt bei"));
            Assert.That(mail?.TextParts?.TextBody, Does.StartWith("KLARTEXT"));
            Assert.That(commands, Has.None.StartsWith("SELECT"));
            Assert.That(commands, Has.None.Contains("UID STORE"));
            Assert.That(commands, Has.None.Contains("BODY["), "Without PEEK, the server would mark the mail as read.");
            Assert.That(commands, Has.None.Contains("BODY.PEEK[]"), "The attachments stay on the server.");
        }
    }

    [Test]
    public async Task TheViewNamesWhatTheMailHolds()
    {
        await using var sync = await CreateSyncedAsync(MailFixtures.Load(FIXTURE));
        var view = MailViewReader.FromServer((await ReadAsync(sync, await sync.GetStoredMailAsync(GetSubject(FIXTURE))))!);
        using (Assert.EnterMultipleScope())
        {
            Assert.That(view.Subject, Is.EqualTo("Ja\u0308hrlicher Bericht – grüße 한"));
            Assert.That(view.SentAt, Is.EqualTo(new DateTimeOffset(2026, 9, 30, 11, 0, 0, TimeSpan.FromHours(2))));
            Assert.That(view.ReceivedAt, Is.EqualTo(new DateTimeOffset(2026, 12, 29, 9, 0, 5, TimeSpan.FromHours(1))));
            Assert.That(view.Importance, Is.EqualTo(MailImportance.HIGH));
            Assert.That(view.EncryptionKind, Is.EqualTo(MailEncryptionKind.NONE));
            Assert.That(view.IsTextTooLarge, Is.False);
            Assert.That(view.BodySource, Is.EqualTo(MailBodySource.HTML));
            Assert.That(view.Body, Does.Contain("a\u0308hnlich wie im Vorjahr. 日本 ł ж"));
            Assert.That(view.Attachments.Select(attachment => attachment.Name), Does.Contain("Ja\u0308hresbericht 日本.pdf"));
            Assert.That(view.Addresses.Select(address => $"{address.Role} {address.DisplayName} {address.Address}"), Is.EqualTo(new[]
            {
                "FROM Änne Müller 日本 aenne.mueller@example.net",
                "TO Max Mustermann max.mustermann@example.org",
                "CC Zoë Şahin zoe@example.org",
            }));
        }
    }

    /// <remarks>
    /// Whoever sees the version of the index instead of the one of the server should not see another mail.
    /// </remarks>
    [TestCase(FIXTURE)]
    [TestCase("priority-with-attachment.eml")]
    [TestCase("idn-sender.eml")]
    [TestCase("smime-enveloped.eml")]
    [TestCase("pgp-mime.eml")]
    public async Task TheIndexShowsTheSameMailAsTheServer(string fixtureName)
    {
        await using var sync = await CreateSyncedAsync(MailFixtures.Load(fixtureName));
        var storedMail = await sync.GetStoredMailAsync(GetSubject(fixtureName));
        var fromIndex = MailViewReader.FromIndex(storedMail);
        var fromServer = MailViewReader.FromServer((await ReadAsync(sync, storedMail))!);
        using (Assert.EnterMultipleScope())
        {
            Assert.That(fromIndex.Subject, Is.EqualTo(fromServer.Subject));
            Assert.That(fromIndex.Addresses, Is.EqualTo(fromServer.Addresses));
            Assert.That(fromIndex.SentAt, Is.EqualTo(fromServer.SentAt));
            Assert.That(fromIndex.ReceivedAt, Is.EqualTo(fromServer.ReceivedAt));
            Assert.That(fromIndex.Importance, Is.EqualTo(fromServer.Importance));
            Assert.That(fromIndex.EncryptionKind, Is.EqualTo(fromServer.EncryptionKind));
            Assert.That(fromIndex.Attachments, Is.EqualTo(fromServer.Attachments));
            Assert.That(fromIndex.Body, Is.EqualTo(fromServer.Body));
            Assert.That(fromIndex.BodySource, Is.EqualTo(fromServer.BodySource));
        }
    }

    [Test]
    public async Task AnEncryptedMailIsNotFetched()
    {
        await using var sync = await CreateSyncedAsync(MailFixtures.Load("smime-enveloped.eml"));
        var storedMail = await sync.GetStoredMailAsync(GetSubject("smime-enveloped.eml"));
        sync.Server.ForgetCommands();

        var mail = await ReadAsync(sync, storedMail);
        var view = MailViewReader.FromServer(mail!);
        using (Assert.EnterMultipleScope())
        {
            Assert.That(mail?.TextParts, Is.Null);
            Assert.That(view.EncryptionKind, Is.EqualTo(MailEncryptionKind.SMIME));
            Assert.That(view.Body, Is.Empty);
            Assert.That(view.Attachments, Is.Empty, "The container of the encrypted content is no attachment of the sender.");
            Assert.That(sync.Server.Commands.Where(command => command.Contains("BODY.PEEK", StringComparison.Ordinal)), Has.All.Contains("BODY.PEEK[HEADER]"));
        }
    }

    [Test]
    public async Task ATextWhichIsTooLargeIsNotFetched()
    {
        var message = new MimeMessage([new MailboxAddress("Erika Musterfrau", "erika.musterfrau@example.org")], [], "Protokoll", new TextPart("plain") { Text = new string('x', (int)ImapMailboxConnector.MAX_TEXT_PART_BYTES + 1) });
        await using var sync = await CreateSyncedAsync(message);
        var view = MailViewReader.FromServer((await ReadAsync(sync, await sync.GetStoredMailAsync("Protokoll")))!);
        using (Assert.EnterMultipleScope())
        {
            Assert.That(view.IsTextTooLarge, Is.True);
            Assert.That(view.Body, Is.Empty);
            Assert.That(view.Subject, Is.EqualTo("Protokoll"));
        }
    }

    [Test]
    public async Task AMailOfAnotherNumberIsNotTheMail()
    {
        await using var sync = await CreateSyncedAsync();
        var storedMail = await sync.GetStoredMailAsync("offer");
        var folders = await sync.GetStoredFoldersAsync();
        var wrongLocation = storedMail with { Locations = (await sync.GetStoredMailAsync("report")).Locations };

        var mail = await sync.LeaseAsync(lease => ServerMailReader.ReadAsync(lease, MailboxSync.MAILBOX_ID, wrongLocation.MailId, wrongLocation.Locations, folders));
        Assert.That(mail.Value, Is.Null, "At this place lies another mail.");
    }

    /// <remarks>
    /// After the server numbered the folder anew, the same number may even belong to the same mail. Only a sync can tell for the whole folder.
    /// </remarks>
    [Test]
    public async Task AFolderWhichWasNumberedAnewIsNotTrusted()
    {
        await using var sync = await CreateSyncedAsync();
        var storedMail = await sync.GetStoredMailAsync("offer");
        sync.Inbox.UidValidity++;
        Assert.That(await ReadAsync(sync, storedMail), Is.Null);
    }

    [Test]
    public async Task AMailWhichLiesInTwoFoldersIsFoundInTheOneWhichIsLeft()
    {
        await using var sync = await MailboxSync.CreateAsync();
        var copies = sync.Mailbox.AddFolder("Kopien");
        copies.Add("offer");
        sync.Track();
        await sync.RunAsync(DataSourceEmbeddingRefreshMode.HASH_CHECK);
        await sync.WaitForIdleAsync();
        var storedMail = await sync.GetStoredMailAsync("offer");
        var copiesFirst = storedMail with { Locations = storedMail.Locations.OrderBy(location => location.FolderPath is "Kopien" ? 0 : 1).ToList() };

        sync.Mailbox.DeleteFolder(copies);
        var mail = await ReadAsync(sync, copiesFirst);
        using (Assert.EnterMultipleScope())
        {
            Assert.That(storedMail.Locations, Has.Count.EqualTo(2));
            Assert.That(mail?.TextParts?.TextBody, Does.Contain("The text of offer."));
            Assert.That(sync.Server.IsClosed, Is.False, "A missing folder is no broken connection.");
        }
    }

    private static async Task<MailboxSync> CreateSyncedAsync(MimeMessage? message = null)
    {
        var sync = await MailboxSync.CreateAsync();
        if (message is not null)
            sync.Inbox.Add("message", message);

        sync.Track();
        await sync.RunAsync(DataSourceEmbeddingRefreshMode.HASH_CHECK);
        await sync.WaitForIdleAsync();
        return sync;
    }

    private static string GetSubject(string fixtureName) => MailTextNormalization.NormalizeHeaderValue(MailFixtures.Load(fixtureName).Subject);

    private static async Task<ServerMail?> ReadAsync(MailboxSync sync, MailRecord storedMail)
    {
        var folders = await sync.GetStoredFoldersAsync();
        var result = await sync.LeaseAsync(lease => ServerMailReader.ReadAsync(lease, MailboxSync.MAILBOX_ID, storedMail.MailId, storedMail.Locations, folders));
        Assert.That(result.Status, Is.EqualTo(MailboxLeaseStatus.DONE));
        return result.Value;
    }
}