using System.Net;

using AIStudio.Tests.Tools.ToolCalling;
using AIStudio.Tools;
using AIStudio.Tools.Web;

namespace AIStudio.Tests.Tools.Web;

/// <summary>
/// Checks that asking for the headers of a page takes the same way as loading it, but leaves the page where it is.
/// </summary>
/// <remarks>
/// The HTTP client reads the trusted root certificates from the settings through the application's service provider, which
/// ToolRegistryTestBase fills for each test.
/// </remarks>
[TestFixture]
[NonParallelizable]
public sealed class WebPageHeadersOnlyTests : ToolRegistryTestBase
{
    [Test]
    public async Task OnlyTheHeadersAreAskedForAlsoAfterARedirect()
    {
        using var server = new LoopbackWebServer();
        var retrievedPage = await RetrieveAsync(server, "/redirect");

        using (Assert.EnterMultipleScope())
        {
            Assert.That(server.Requests, Is.EqualTo(new[] { "HEAD /redirect HTTP/1.1", "HEAD /page HTTP/1.1" }));
            Assert.That(retrievedPage.Page.FinalUrl, Is.EqualTo(server.Address("/page")));
            Assert.That(retrievedPage.Page.ContentType, Is.EqualTo("text/html"));
            Assert.That(retrievedPage.Page.Body, Is.Empty);
            Assert.That(retrievedPage.ExtractedPage.Markdown, Is.Empty);
        }
    }

    [Test]
    public async Task ARedirectToAnotherPlaceIsNotFollowed()
    {
        using var otherServer = new LoopbackWebServer();
        using var server = new LoopbackWebServer(otherServer.Address("/page").AbsoluteUri);

        var allowedPort = server.Port;

        await Assert.ThrowsAsync<WebPageAccessBlockedException>(() => RetrieveAsync(server, "/redirect", address => address.Port == allowedPort));
        Assert.That(otherServer.Requests, Is.Empty);
    }

    [Test]
    public async Task AMissingPageArrivesAsAnHttpError()
    {
        using var server = new LoopbackWebServer();
        var exception = await Assert.ThrowsAsync<WebPageHttpErrorException>(() => RetrieveAsync(server, "/missing"));

        Assert.That(exception!.StatusCode, Is.EqualTo(HttpStatusCode.NotFound));
    }

    private static Task<RetrievedWebPage> RetrieveAsync(LoopbackWebServer server, string path, Func<Uri, bool>? isTargetAllowed = null) => new WebPageRetrievalService(new HTMLParser()).RetrieveAsync(server.Address(path), new()
    {
        TimeoutSeconds = 10,
        TargetChosenByUser = true,
        IsTargetAllowed = isTargetAllowed,
        OnlySource = true,
        OnlyHeaders = true,
    });
}