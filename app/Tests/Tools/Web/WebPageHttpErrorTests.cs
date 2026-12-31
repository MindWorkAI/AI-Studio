using System.Net;

using AIStudio.Tests.Tools.ToolCalling;
using AIStudio.Tools;
using AIStudio.Tools.Web;

namespace AIStudio.Tests.Tools.Web;

/// <summary>
/// Checks that a web page which answers with an HTTP error arrives as such.
/// </summary>
/// <remarks>
/// Search services list pages which are gone all the time. The web search, the tools, and the import of web
/// content tell such an answer apart from a failure of AI Studio by this exception, and log it as a warning
/// without a stack trace; everything which handles every failed page alike still sees an
/// InvalidOperationException.<br/><br/>
/// The HTTP client reads the trusted root certificates from the settings through the application's service
/// provider, which ToolRegistryTestBase fills for each test.
/// </remarks>
[TestFixture]
[NonParallelizable]
public sealed class WebPageHttpErrorTests : ToolRegistryTestBase
{
    [Test]
    public async Task APageWhichIsGoneArrivesAsAnHttpErrorWithItsStatusCode()
    {
        using var server = new LoopbackWebServer();
        var service = new WebPageRetrievalService(new HTMLParser());

        var exception = await Assert.ThrowsAsync<WebPageHttpErrorException>(() => service.RetrieveAsync(server.Address("/missing"), new WebPageRetrievalOptions
        {
            TimeoutSeconds = 10,
            TargetChosenByUser = true,
        }));

        using (Assert.EnterMultipleScope())
        {
            Assert.That(exception!.StatusCode, Is.EqualTo(HttpStatusCode.NotFound));
            Assert.That(exception.Message, Does.StartWith("Loading the web page failed:"));
            Assert.That(exception.Message, Does.Contain("404"));
            Assert.That(exception, Is.InstanceOf<InvalidOperationException>(), "Whatever handles every failed page alike keeps doing so.");
            Assert.That(exception.RetryAfter, Is.Null);
        }
    }

    [Test]
    public async Task AServerWhichWantsFewerRequestsSaysWhenToComeBack()
    {
        using var server = new LoopbackWebServer();
        var service = new WebPageRetrievalService(new HTMLParser());

        var exception = await Assert.ThrowsAsync<WebPageHttpErrorException>(() => service.RetrieveAsync(server.Address("/busy"), new WebPageRetrievalOptions
        {
            TimeoutSeconds = 10,
            TargetChosenByUser = true,
        }));

        using (Assert.EnterMultipleScope())
        {
            Assert.That(exception!.StatusCode, Is.EqualTo(HttpStatusCode.TooManyRequests));
            Assert.That(exception.RetryAfter?.Delta, Is.EqualTo(TimeSpan.FromMinutes(2)));
        }
    }

    [Test]
    public async Task APageWhichAnswersIsNoHttpError()
    {
        using var server = new LoopbackWebServer();
        var service = new WebPageRetrievalService(new HTMLParser());

        var retrievedPage = await service.RetrieveAsync(server.Address("/page"), new WebPageRetrievalOptions
        {
            TimeoutSeconds = 10,
            TargetChosenByUser = true,
        });

        Assert.That(retrievedPage.ExtractedPage.Markdown, Does.Contain("travel policy"));
    }
}