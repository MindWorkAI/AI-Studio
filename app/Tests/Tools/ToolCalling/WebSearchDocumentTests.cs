using AIStudio.Tools;
using AIStudio.Tools.ToolCallingSystem.ToolCallingImplementations;
using AIStudio.Tools.ToolCallingSystem.ToolCallingImplementations.WebSearch;
using AIStudio.Tools.Web;

namespace AIStudio.Tests.Tools.ToolCalling;

/// <summary>
/// Checks which hits of a web search are read when they turn out to be documents, such as PDFs.
/// </summary>
/// <remarks>
/// Documents follow read_web_page.documentAccess, so that one setting decides for every tool. A hit
/// of the web search lies on a public address, so it is never internal: by default, no document of
/// the web is read, as before the web search could read documents at all.
/// </remarks>
[TestFixture]
public sealed class WebSearchDocumentTests
{
    private static readonly Uri GIVEN = new("https://example.org/given.pdf");
    private static readonly Uri FOUND = new("https://example.org/found.pdf");

    private static Func<Uri, WebDocumentOptions?>? Create(DocumentAccess documentAccess) =>
        WebSearchTool.CreateDocumentOptions(new WebDocumentSettings(documentAccess, 1024), 100_000, hit => hit == GIVEN, reportingScope: null);

    [TestCase(DocumentAccess.OFF)]
    [TestCase(DocumentAccess.ONLY_CONFIGURED_SERVICES)]
    public void WithoutPublicDocumentsNoHitReadsOne(DocumentAccess documentAccess)
    {
        Assert.That(Create(documentAccess), Is.Null, "A hit of the web search is never internal.");
    }

    [Test]
    public void WithAllAddressesEveryHitReadsItsDocument()
    {
        var create = Create(DocumentAccess.UNRESTRICTED)!;
        using (Assert.EnterMultipleScope())
        {
            Assert.That(create(GIVEN), Is.Not.Null);
            Assert.That(create(FOUND), Is.Not.Null);
            Assert.That(create(FOUND)!.MaxBytes, Is.EqualTo(1024), "The size limit of Read Web Page applies.");
            Assert.That(create(FOUND)!.MaxCharacters, Is.EqualTo(100_000), "A document may take the whole budget when the other hits fail.");
        }
    }

    [Test]
    public void WithTheLinksOfTheChatOnlyAGivenHitReadsItsDocument()
    {
        var create = Create(DocumentAccess.ONLY_LINKS_FROM_CHAT)!;
        using (Assert.EnterMultipleScope())
        {
            Assert.That(create(GIVEN), Is.Not.Null, "The address stood in the chat before the search found it.");
            Assert.That(create(FOUND), Is.Null, "The search found it, so the chat did not give it.");
        }
    }

    [TestCase(false, false, false)]
    [TestCase(true, false, true)]
    [TestCase(false, true, true)]
    public void ADocumentCutWhileItWasReadIsTruncatedAlthoughItFitsTheBudget(bool isCutAtCharacterLimit, bool hasUnreadableParts, bool expected)
    {
        var result = new WebSearchPageResult(Candidate(FOUND), Document(FOUND, "The beginning of a long report.", isCutAtCharacterLimit, hasUnreadableParts), WebSearchPageRetrievalOutcome.RETRIEVED);

        WebSearchResultRetrievalService.ApplyContentBudget([result], maxTotalContentCharacters: 100_000, minContentCharactersPerResult: 1_000);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(result.ReturnedMarkdown, Is.EqualTo("The beginning of a long report."), "The text fits the budget, so it is returned whole.");
            Assert.That(result.ContentTruncated, Is.EqualTo(expected), "The model must learn that the document goes on, or misses parts, even when its text fits.");
        }
    }

    private static SearchCandidate Candidate(Uri url) => new()
    {
        Rank = 1,
        RetrievalUrl = url,
        OriginalUrls = [url.AbsoluteUri],
        Backends = [],
        Title = "Report",
        Snippet = string.Empty,
        PublishedDate = string.Empty,
    };

    private static RetrievedWebPage Document(Uri url, string text, bool isCutAtCharacterLimit, bool hasUnreadableParts) => new()
    {
        Page = new HTMLParserWebPage
        {
            RequestedUrl = url,
            FinalUrl = url,
            ContentType = "application/pdf",
            Body = string.Empty,
        },
        ContentKind = WebContentKind.DOCUMENT,
        ExtractedPage = new ExtractedWebPage
        {
            Title = "report.pdf",
            Description = string.Empty,
            Authors = [],
            PublishedTime = string.Empty,
            ModifiedTime = string.Empty,
            Language = string.Empty,
            SiteName = string.Empty,
            CanonicalUrl = null,
            Markdown = text,
            Outline = [],
        },
        RetrievedAtUtc = DateTimeOffset.UtcNow,
        IsCutAtCharacterLimit = isCutAtCharacterLimit,
        HasUnreadableParts = hasUnreadableParts,
    };
}