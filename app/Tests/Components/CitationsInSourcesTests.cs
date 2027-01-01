using System.Net;

using AIStudio.Components;
using AIStudio.Tools;

using static AIStudio.Tests.Components.AppComponentRenderer;

namespace AIStudio.Tests.Components;

/// <summary>
/// Checks that the list of sources shows how to cite a paper, and leaves every other source as it was.
/// </summary>
/// <remarks>
/// How a citation reads is checked by BibliographicReferenceFormatterTests. Nobody can click here, so what the button puts
/// into the clipboard is not checked.
/// </remarks>
[TestFixture]
public sealed class CitationsInSourcesTests
{
    private const string MAILBOX_ID = "6a1f2b3c-4d5e-4f60-8a7b-9c0d1e2f3a4b";

    private static readonly Source PAPER = new("The Large N Limit (Web version: 2 Größen)", "https://arxiv.org/abs/hep-th/9711200v3", SourceOrigin.TOOL)
    {
        Reference = new()
        {
            Type = BibliographicReferenceType.PREPRINT,
            Title = "The <i>Large N</i> Limit",
            Authors = ["Juan M. Maldacena", "山田 太郎"],
            AuthorCount = 2,
            Year = 1997,
            ArxivId = "hep-th/9711200",
            Version = "3",
            Venue = "Adv.Theor.Math.Phys.2:231-252,1998",
            Doi = "10.1023/A:1026654312961",
            License = "https://creativecommons.org/licenses/by/4.0/",
        },
    };

    private static readonly TestCaseData<Source>[] OTHER_SOURCES =
    [
        new(new("Bericht", "https://example.org/bericht", SourceOrigin.LLM)) { TestName = "{m}(web page)" },
        new(new("Größe 日本.pdf (Page 3)", "file:///Users/someone/Gr%C3%B6%C3%9Fe%20%E6%97%A5%E6%9C%AC.pdf#page=3", SourceOrigin.RAG)) { TestName = "{m}(document)" },
        new(new("Mail: Übersicht — Erika Musterfrau, 2026-12-29", SourceExtensions.CreateMailSourceUrl(MAILBOX_ID, "mail-1"), SourceOrigin.TOOL)) { TestName = "{m}(mail)" },
        new(new("handbook.pdf", SourceExtensions.CreateRetrievalSourceUrl("handbook.pdf", "docs/handbook.pdf"), SourceOrigin.RAG)) { TestName = "{m}(data source)" },
    ];

    private AppComponentRenderer renderer = null!;

    [SetUp]
    public void CreateRenderer()
    {
        this.renderer = new();
        this.renderer.UseMailboxes(MAILBOX_ID);
    }

    [TearDown]
    public async Task DisposeRendererAsync() => await this.renderer.DisposeAsync();

    [Test]
    public async Task ThePaperIsCitedBelowItsTitle()
    {
        var html = await this.RenderAsync(PAPER);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(TextOf(html), Does.Contain($"{PAPER.Title} Juan M. Maldacena, 山田 太郎 (1997)."), "The title names what the AI read, and the citation follows.");
            Assert.That(WebUtility.HtmlDecode(html), Does.Contain("The <i>Large N</i> Limit. Preprint, arXiv:hep-th/9711200v3. Published in: Adv.Theor.Math.Phys.2:231-252,1998. <"));
            Assert.That(html, Does.Not.Contain("<i>Large N</i>"), "The title of a paper is text, never markup.");
            Assert.That(html, Does.Contain("href=\"https://arxiv.org/abs/hep-th/9711200v3\"").And.Contain("href=\"https://doi.org/10.1023/A:1026654312961\"").And.Contain("href=\"https://creativecommons.org/licenses/by/4.0/\""));
            Assert.That(TextOf(html), Does.Contain("https://doi.org/10.1023/A:1026654312961 CC BY 4.0"));
            Assert.That(ShowsIcon(html, AppIcons.COPY_CITATION), Is.True);
        }
    }

    [TestCaseSource(nameof(OTHER_SOURCES))]
    public async Task EveryOtherSourceStaysAsItWas(Source source)
    {
        var html = await this.RenderAsync(source);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(TextOf(html), Does.Contain(source.Title));
            Assert.That(html, Does.Not.Contain("mud-typography-body2"));
            Assert.That(ShowsIcon(html, AppIcons.COPY_CITATION), Is.False);
        }
    }

    [Test]
    public async Task WithoutAnythingToCiteThereIsNoButton()
    {
        var html = await this.RenderAsync(new("Paper", "https://example.org/paper", SourceOrigin.TOOL) { Reference = new() });

        using (Assert.EnterMultipleScope())
        {
            Assert.That(html, Does.Not.Contain("mud-typography-body2"));
            Assert.That(ShowsIcon(html, AppIcons.COPY_CITATION), Is.False);
        }
    }

    private Task<string> RenderAsync(Source source) => this.renderer.RenderAsync<SourcesList>(new() { [nameof(SourcesList.Sources)] = new List<Source> { source } });
}