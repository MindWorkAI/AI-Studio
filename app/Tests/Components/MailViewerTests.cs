using System.Net;
using System.Text.RegularExpressions;

using AIStudio.Components;
using AIStudio.Tests.Tools.Mail;
using AIStudio.Tools;
using AIStudio.Tools.Mail;
using AIStudio.Tools.Services;
using AIStudio.Tools.Services.Indexing;

using MimeKit;

using MudBlazor;

using static AIStudio.Tests.Components.AppComponentRenderer;

namespace AIStudio.Tests.Components;

/// <summary>
/// Checks what the user sees of a mail, from its server as well as when the server cannot be reached.
/// </summary>
/// <remarks>
/// The mail server is a scripted one, see ScriptedMailbox. MailViewLoaderTests check how the mail is found.
/// </remarks>
[TestFixture]
public sealed partial class MailViewerTests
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
    public async Task TheImagesOfTheMailAppearOnceTheUserAsksForThem()
    {
        await using var sync = await CreateSyncedAsync(MailFixtures.Load("images-and-attachments.eml"));
        var html = await this.RenderAsync(sync, new SyncedMailboxAccess(sync), "Ja\u0308hrlicher Bericht – grüße 한", () => this.SwitchAsync(isOn: true));
        var text = TextOf(html);
        using (Assert.EnterMultipleScope())
        {
            Assert.That(ImageAddresses(html), Has.Count.EqualTo(3), "The logo twice, and the line.");
            Assert.That(ImageAddresses(html), Has.All.StartsWith("data:image/"));
            Assert.That(text, Does.Contain("Some images are missing. Neither PNG, nor JPEG, nor GIF, nor WebP, which are the only kinds of images AI Studio shows in mails: 2"));
            Assert.That(text, Does.Not.Contain("Try again"));
            Assert.That(html, Does.Not.Contain("srcset").And.Not.Contain("url(").And.Not.Contain("href"));
        }
    }

    [Test]
    public async Task TheImagesDisappearAgain()
    {
        await using var sync = await CreateSyncedAsync(MailFixtures.Load("images-and-attachments.eml"));
        var html = await this.RenderAsync(sync, new SyncedMailboxAccess(sync), "Ja\u0308hrlicher Bericht – grüße 한", async () =>
        {
            await this.SwitchAsync(isOn: true);
            await this.SwitchAsync(isOn: false);
        });

        using (Assert.EnterMultipleScope())
        {
            Assert.That(html, Does.Not.Contain("<img"));
            Assert.That(TextOf(html), Does.Not.Contain("Some images are missing."));
        }
    }

    /// <remarks>
    /// Newsletters link most of their images.
    /// </remarks>
    [Test]
    public async Task AnImageWithinALinkIsShownToo()
    {
        await using var sync = await CreateSyncedAsync(CreateHtmlMessage("""<p>Angebot</p><a href="https://shop.example.net/angebot"><img src="data:image/gif;base64,R0lGODlhAQABAA" alt="Zum Angebot"></a>"""));
        var html = await this.RenderAsync(sync, new SyncedMailboxAccess(sync), "Rundbrief", () => this.SwitchAsync(isOn: true));
        using (Assert.EnterMultipleScope())
        {
            Assert.That(ImageAddresses(html), Is.EqualTo(new[] { "data:image/gif;base64,R0lGODlhAQABAA==" }));
            Assert.That(this.renderer.Find<ConfirmedLink>().Select(link => link.Target.Address), Has.Some.EqualTo("https://shop.example.net/angebot"));
        }
    }

    /// <remarks>
    /// Some newsletters are nothing but images, with or without a plain text next to them.
    /// </remarks>
    [Test]
    public async Task AMailOfNothingButImagesShowsThem([Values] bool hasPlainText)
    {
        var message = CreateHtmlMessage("""<img src="data:image/gif;base64,R0lGODlhAQABAA" alt="">""", hasPlainText ? "Im Browser ansehen" : null);
        await using var sync = await CreateSyncedAsync(message);
        var htmlBefore = await this.RenderAsync(sync, new SyncedMailboxAccess(sync), "Rundbrief");
        var html = await this.RenderAsync(sync, new SyncedMailboxAccess(sync), "Rundbrief", () => this.SwitchAsync(isOn: true));
        using (Assert.EnterMultipleScope())
        {
            Assert.That(TextOf(htmlBefore), Does.Contain(hasPlainText ? "Im Browser ansehen" : "This mail has no text."));
            Assert.That(ImageAddresses(html), Has.Count.EqualTo(1));
            Assert.That(TextOf(html), Does.Not.Contain("This mail has no text."));
        }
    }

    [Test]
    public async Task ImagesTheServerDidNotDeliverCanBeAskedForAgain()
    {
        await using var sync = await CreateSyncedAsync(MailFixtures.Load("images-and-attachments.eml"));
        var loader = new MailViewLoader(new SyncedMailboxAccess(sync), sync.Store.Client, MailboxSync.MAILBOX_ID, (await sync.GetStoredMailAsync("Ja\u0308hrlicher Bericht – grüße 한")).MailId) { ImageTimeLimit = TimeSpan.Zero };
        var text = TextOf(await this.RenderAsync(loader, () => this.SwitchAsync(isOn: true)));
        Assert.That(text, Does.Contain("Not loaded from the mail server: 3").And.Contain("Try again"));
    }

    [Test]
    public async Task AMailWithoutImagesOffersNoSwitch()
    {
        await using var sync = await CreateSyncedAsync(CreateHtmlMessage("<p>Nur Text</p>"));
        await this.RenderAsync(sync, new SyncedMailboxAccess(sync), "Rundbrief");
        Assert.That(this.renderer.Find<MudSwitch<bool>>(), Is.Empty);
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
        CreateMessage(subject, new TextPart("plain") { Text = text });

    /// <summary>
    /// Writes a mail with the subject "Rundbrief".
    /// </summary>
    internal static MimeMessage CreateHtmlMessage(string html, string? plainText = null)
    {
        var htmlPart = new TextPart("html") { Text = html };
        return CreateMessage("Rundbrief", plainText is null ? htmlPart : new MultipartAlternative { new TextPart("plain") { Text = plainText }, htmlPart });
    }

    private static MimeMessage CreateMessage(string subject, MimeEntity body) =>
        new([new MailboxAddress("Erika Musterfrau", "erika.musterfrau@example.org")], [new MailboxAddress("Max Mustermann", "max.mustermann@example.org")], subject, body);

    /// <summary>
    /// Syncs a mailbox which holds the given mail next to the usual ones.
    /// </summary>
    internal static async Task<MailboxSync> CreateSyncedAsync(MimeMessage? message = null)
    {
        var sync = await MailboxSync.CreateAsync();
        if (message is not null)
            sync.Inbox.Add("message", message);

        sync.Track();
        await sync.RunAsync(DataSourceEmbeddingRefreshMode.HASH_CHECK);
        await sync.WaitForIdleAsync();
        return sync;
    }

    private async Task<string> RenderAsync(MailboxSync sync, IMailboxAccess access, string subject, Func<Task>? useAsync = null) =>
        await this.RenderAsync(new MailViewLoader(access, sync.Store.Client, MailboxSync.MAILBOX_ID, (await sync.GetStoredMailAsync(subject)).MailId), useAsync);

    private Task<string> RenderAsync(MailViewLoader loader, Func<Task>? useAsync = null) =>
        this.renderer.RenderAsync<MailViewer>(new() { [nameof(MailViewer.Loader)] = loader }, useAsync ?? (static () => Task.CompletedTask));

    /// <summary>
    /// Does what the user does with the switch for the images which came with the mail.
    /// </summary>
    private Task SwitchAsync(bool isOn) => this.renderer.Find<MudSwitch<bool>>()[0].ValueChanged.InvokeAsync(isOn);

    /// <summary>
    /// The addresses of the images which an HTML text shows.
    /// </summary>
    internal static List<string> ImageAddresses(string html) => ImageAddress().Matches(html).Select(match => WebUtility.HtmlDecode(match.Groups["address"].Value)).ToList();

    [GeneratedRegex("""<img[^>]* src="(?<address>[^"]*)""")]
    private static partial Regex ImageAddress();
}