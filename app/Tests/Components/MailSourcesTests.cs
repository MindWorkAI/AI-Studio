using AIStudio.Components;
using AIStudio.Settings.DataModel;
using AIStudio.Tools;
using AIStudio.Tools.RAG;

using static AIStudio.Tests.Components.AppComponentRenderer;

namespace AIStudio.Tests.Components;

/// <summary>
/// Checks where the user can open a mail which an answer rests on: in the list of sources, and next to the passage the AI received.
/// </summary>
/// <remarks>
/// FileActionsTests check the button itself, and MailViewerTests what it opens.
/// </remarks>
[TestFixture]
public sealed class MailSourcesTests
{
    private const string MAILBOX_ID = "6a1f2b3c-4d5e-4f60-8a7b-9c0d1e2f3a4b";

    private static readonly Source MAIL = new("Mail: Übersicht 日本 — Erika Musterfrau, 2026-12-29", SourceExtensions.CreateMailSourceUrl(MAILBOX_ID, "mail-1"), SourceOrigin.TOOL);

    private AppComponentRenderer renderer = null!;

    [SetUp]
    public void CreateRenderer() => this.renderer = new();

    [TearDown]
    public async Task DisposeRendererAsync() => await this.renderer.DisposeAsync();

    [Test]
    public async Task TheTitleOfAMailOpensIt()
    {
        this.renderer.UseMailboxes(MAILBOX_ID);
        var html = await this.RenderListAsync(MAIL);
        using (Assert.EnterMultipleScope())
        {
            Assert.That(TextOf(html), Does.Contain(MAIL.Title));
            Assert.That(html, Does.Contain("mud-link"));
            Assert.That(html, Does.Not.Contain("href"), "No browser understands the address.");
        }
    }

    [Test]
    public async Task TheTitleOfAMailWhoseMailboxIsGoneStaysText()
    {
        this.renderer.UseMailboxes("another-mailbox");
        var html = await this.RenderListAsync(MAIL);
        using (Assert.EnterMultipleScope())
        {
            Assert.That(TextOf(html), Does.Contain(MAIL.Title));
            Assert.That(html, Does.Not.Contain("mud-link"));
        }
    }

    [TestCase(PreviewFeatures.PRE_RAG_2024)]
    [TestCase(PreviewFeatures.PRE_MAILBOXES_2026)]
    public async Task WithoutThePreviewOfMailboxesTheTitleStaysText(PreviewFeatures missingPreview)
    {
        this.renderer.UseMailboxes(MAILBOX_ID);
        this.renderer.Settings.ConfigurationData.App.EnabledPreviewFeatures.Remove(missingPreview);
        Assert.That(await this.RenderListAsync(MAIL), Does.Not.Contain("mud-link"));
    }

    [Test]
    public async Task AWebPageKeepsItsLink()
    {
        this.renderer.UseMailboxes(MAILBOX_ID);
        Assert.That(await this.RenderListAsync(new("Bericht", "https://example.org/bericht", SourceOrigin.TOOL)), Does.Contain("href=\"https://example.org/bericht\""));
    }

    [Test]
    public async Task NextToThePassageOfAMailIsAButtonWhichShowsTheMail()
    {
        this.renderer.UseMailboxes(MAILBOX_ID);
        var html = await this.RenderPassageAsync(MAIL.ToMailPassage("Der *Bericht* liegt bei: [Bank](https://phishing.example.net)"));
        using (Assert.EnterMultipleScope())
        {
            Assert.That(ShowsIcon(html, AppIcons.MAIL_SHOW), Is.True);
            Assert.That(TextOf(html), Does.Contain("Der Bericht liegt bei: Bank"));
            Assert.That(html, Does.Not.Contain("href"), "A link of a mail asks first, here as well.");
        }
    }

    [Test]
    public async Task ThePassageOfAWebPageOpensThePage()
    {
        this.renderer.UseMailboxes(MAILBOX_ID);
        var html = await this.RenderPassageAsync(new Source("Bericht", "https://example.org/bericht", SourceOrigin.TOOL).ToWebPagePassage("Der Bericht."));
        using (Assert.EnterMultipleScope())
        {
            Assert.That(ShowsIcon(html, AppIcons.MAIL_SHOW), Is.False);
            Assert.That(html, Does.Contain("href=\"https://example.org/bericht\""));
        }
    }

    private Task<string> RenderListAsync(Source source) => this.renderer.RenderAsync<SourcesList>(new() { [nameof(SourcesList.Sources)] = new List<Source> { source } });

    private Task<string> RenderPassageAsync(SourcePassage passage) => this.renderer.RenderAsync<SourcePassageView>(new() { [nameof(SourcePassageView.Passage)] = passage });
}