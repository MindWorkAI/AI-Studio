using System.Net;

using AIStudio.Components;
using AIStudio.Tests.Tools.Mail;
using AIStudio.Tools;
using AIStudio.Tools.Mail;
using AIStudio.Tools.Services;
using AIStudio.Tools.Services.Indexing;

using MimeKit;

using static AIStudio.Tests.Components.AppComponentRenderer;

namespace AIStudio.Tests.Components;

/// <summary>
/// Checks what the user sees of a mail, from its server as well as when the server cannot be reached.
/// </summary>
/// <remarks>
/// The mail server is a scripted one, see ScriptedMailbox. MailViewLoaderTests check how the mail is found.
/// </remarks>
[TestFixture]
public sealed class MailViewerTests
{
    private const string LAST_SYNC = "You see the mail as the last sync left it.";

    private AppComponentRenderer renderer = null!;

    [OneTimeSetUp]
    public void CreateRenderer() => this.renderer = new();

    [OneTimeTearDown]
    public async Task DisposeRendererAsync() => await this.renderer.DisposeAsync();

    /// <remarks>
    /// The mail tries every way to load an image from the web: in elements, attributes, styles, and as Markdown in its text.
    /// </remarks>
    [Test]
    public async Task AMailShowsItsDetailsAndItsTextButNoImage()
    {
        await using var sync = await CreateSyncedAsync(MailFixtures.Load("images-and-attachments.eml"));
        var html = await this.RenderAsync(sync, new SyncedMailboxAccess(sync), "Ja\u0308hrlicher Bericht – grüße 한");
        var text = TextOf(html);
        using (Assert.EnterMultipleScope())
        {
            Assert.That(text, Does.Contain("From Änne Müller 日本 <aenne.mueller@example.net> To Max Mustermann <max.mustermann@example.org> Cc Zoë Şahin <zoe@example.org> Date"));
            Assert.That(text, Does.Contain("Ja\u0308hresbericht 日本.pdf ("));
            Assert.That(text, Does.Contain("High importance"));
            Assert.That(text, Does.Contain("a\u0308hnlich wie im Vorjahr. 日本 ł ж"));
            Assert.That(text, Does.Not.Contain(LAST_SYNC));
            Assert.That(html, Does.Not.Contain("<img").And.Not.Contain(" src=").And.Not.Contain("srcset").And.Not.Contain("url("));
            Assert.That(html, Does.Not.Contain("href"), "A link asks first.");
        }
    }

    [Test]
    public async Task AMailInPlainTextStartsAsPlainText()
    {
        await using var sync = await CreateSyncedAsync(CreateMessage("Zahlen", "Umsatz: *5* Mio.\nGewinn: _2_ Mio."));
        var html = await this.RenderAsync(sync, new SyncedMailboxAccess(sync), "Zahlen");
        Assert.That(WebUtility.HtmlDecode(html), Does.Contain("<pre class=\"content-viewer-plain\">Umsatz: *5* Mio.\nGewinn: _2_ Mio."));
    }

    [TestCase("smime-enveloped.eml", "Encrypted (S/MIME)", "This mail is encrypted")]
    [TestCase("smime-opaque-signed.eml", "Enclosed in its signature (S/MIME)", "enclosed in its S/MIME signature")]
    [TestCase("microsoft-irm.eml", "Protected (Microsoft Information Rights Management)", "This mail is protected")]
    public async Task AnEncryptedMailSaysWhyItHasNoText(string fixtureName, string expectedLabel, string expectedExplanation)
    {
        var message = MailFixtures.Load(fixtureName);
        await using var sync = await CreateSyncedAsync(message);
        var html = await this.RenderAsync(sync, new SyncedMailboxAccess(sync), MailTextNormalization.NormalizeHeaderValue(message.Subject));
        using (Assert.EnterMultipleScope())
        {
            Assert.That(TextOf(html), Does.Contain(expectedLabel).And.Contain(expectedExplanation));
            Assert.That(ShowsIcon(html, AppIcons.MAIL_ENCRYPTED), Is.True);
            Assert.That(html, Does.Not.Contain("content-viewer"));
        }
    }

    [Test]
    public async Task AMailWithoutATextSaysSo()
    {
        await using var sync = await CreateSyncedAsync(CreateMessage("Nur Betreff", string.Empty));
        Assert.That(TextOf(await this.RenderAsync(sync, new SyncedMailboxAccess(sync), "Nur Betreff")), Does.Contain("This mail has no text."));
    }

    [TestCase(MailboxLeaseStatus.SIGN_IN_REFUSED, "The mail server refused to sign you in.", false)]
    [TestCase(MailboxLeaseStatus.PASSWORD_UNREADABLE, "The password of the mailbox could not be read", false)]
    [TestCase(MailboxLeaseStatus.SERVER_NOT_ALLOWED, "Your organization allows mailboxes only on its own mail servers", false)]
    [TestCase(MailboxLeaseStatus.TIMED_OUT, "The mail server took too long to answer.", true)]
    [TestCase(MailboxLeaseStatus.NOT_AVAILABLE, "AI Studio cannot reach the mailbox right now.", true)]
    public async Task AServerNobodyReachesLeavesTheMailOfTheLastSync(MailboxLeaseStatus refusal, string expectedReason, bool offersToTryAgain)
    {
        await using var sync = await CreateSyncedAsync();
        var text = TextOf(await this.RenderAsync(sync, new SyncedMailboxAccess(sync) { Refusal = refusal }, "offer"));
        using (Assert.EnterMultipleScope())
        {
            Assert.That(text, Does.Contain(expectedReason));
            Assert.That(text, Does.Contain(LAST_SYNC));
            Assert.That(text, Does.Contain("The text of offer."));
            Assert.That(text.Contains("Try again", StringComparison.Ordinal), Is.EqualTo(offersToTryAgain));
        }
    }

    [Test]
    public async Task ADeletedMailStaysReadableUntilTheViewerCloses()
    {
        await using var sync = await CreateSyncedAsync();
        var storedMail = await sync.GetStoredMailAsync("offer");
        sync.Inbox.Remove("offer");
        var text = TextOf(await this.RenderAsync(new MailViewLoader(new SyncedMailboxAccess(sync), sync.Store.Client, MailboxSync.MAILBOX_ID, storedMail.MailId)));
        using (Assert.EnterMultipleScope())
        {
            Assert.That(text, Does.Contain("AI Studio cannot find the mail on the server anymore."));
            Assert.That(text, Does.Contain("The text of offer."));
            Assert.That(text, Does.Not.Contain("Try again"));
        }
    }

    [Test]
    public async Task AMailTheIndexForgotShowsOnlyTheReason()
    {
        await using var sync = await CreateSyncedAsync();
        var text = TextOf(await this.RenderAsync(new MailViewLoader(new SyncedMailboxAccess(sync), sync.Store.Client, MailboxSync.MAILBOX_ID, "unknown")));
        using (Assert.EnterMultipleScope())
        {
            Assert.That(text, Does.Contain("AI Studio cannot find the mail on the server anymore."));
            Assert.That(text, Does.Not.Contain(LAST_SYNC).And.Not.Contain("Text of the mail"));
        }
    }

    [Test]
    public async Task OnlyAnotherSenderOrAnotherAddressForRepliesIsNamed([Values] bool isAnotherAddress)
    {
        var message = CreateMessage("Rundbrief", "Hallo!");
        message.Sender = new MailboxAddress("Versand", isAnotherAddress ? "versand@example.net" : "Erika.Musterfrau@example.org");
        message.ReplyTo.Add(new MailboxAddress("Antworten", isAnotherAddress ? "antworten@example.net" : "erika.musterfrau@example.org"));

        await using var sync = await CreateSyncedAsync(message);
        var text = TextOf(await this.RenderAsync(sync, new SyncedMailboxAccess(sync), "Rundbrief"));
        using (Assert.EnterMultipleScope())
        {
            Assert.That(text.Contains("Sent by Versand <versand@example.net>", StringComparison.Ordinal), Is.EqualTo(isAnotherAddress));
            Assert.That(text.Contains("Replies go to Antworten <antworten@example.net>", StringComparison.Ordinal), Is.EqualTo(isAnotherAddress));
            Assert.That(text.Contains("Sent by", StringComparison.Ordinal), Is.EqualTo(isAnotherAddress));
        }
    }

    private static MimeMessage CreateMessage(string subject, string text) =>
        new([new MailboxAddress("Erika Musterfrau", "erika.musterfrau@example.org")], [new MailboxAddress("Max Mustermann", "max.mustermann@example.org")], subject, new TextPart("plain") { Text = text });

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

    private async Task<string> RenderAsync(MailboxSync sync, IMailboxAccess access, string subject) =>
        await this.RenderAsync(new MailViewLoader(access, sync.Store.Client, MailboxSync.MAILBOX_ID, (await sync.GetStoredMailAsync(subject)).MailId));

    private Task<string> RenderAsync(MailViewLoader loader) => this.renderer.RenderAsync<MailViewer>(new() { [nameof(MailViewer.Loader)] = loader });
}