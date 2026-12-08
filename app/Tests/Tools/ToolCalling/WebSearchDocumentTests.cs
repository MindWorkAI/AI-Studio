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
        WebSearchTool.CreateDocumentOptions(documentAccess, 1024, 100_000, hit => hit == GIVEN, reportingScope: null);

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
        Assert.Multiple(() =>
        {
            Assert.That(create(GIVEN), Is.Not.Null);
            Assert.That(create(FOUND), Is.Not.Null);
            Assert.That(create(FOUND)!.MaxBytes, Is.EqualTo(1024), "The size limit of Read Web Page applies.");
            Assert.That(create(FOUND)!.MaxCharacters, Is.EqualTo(100_000), "A document may take the whole budget when the other hits fail.");
        });
    }

    [Test]
    public void WithTheLinksOfTheChatOnlyAGivenHitReadsItsDocument()
    {
        var create = Create(DocumentAccess.ONLY_LINKS_FROM_CHAT)!;
        Assert.Multiple(() =>
        {
            Assert.That(create(GIVEN), Is.Not.Null, "The address stood in the chat before the search found it.");
            Assert.That(create(FOUND), Is.Null, "The search found it, so the chat did not give it.");
        });
    }
}