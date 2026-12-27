using AIStudio.Tests.Tools.ToolCalling;
using AIStudio.Tools;
using AIStudio.Tools.Web;

namespace AIStudio.Tests.Tools.Web;

/// <summary>
/// Checks that a web page whose server closes the connection arrives as a page which could not be reached.
/// </summary>
/// <remarks>
/// Servers which refuse readers without a browser often just close the connection. The web search, the tools, and
/// the import of web content tell such a page apart from a failure of AI Studio by this exception, and log it as a
/// warning without a stack trace; everything which handles every failed page alike still sees an
/// InvalidOperationException.<br/><br/>
/// The HTTP client reads the trusted root certificates from the settings through the application's service
/// provider, which ToolRegistryTestBase fills for each test.
/// </remarks>
[TestFixture]
[NonParallelizable]
public sealed class WebPageUnreachableTests : ToolRegistryTestBase
{
    [Test]
    public async Task AServerWhichClosesTheConnectionBeforeItAnswersIsOutOfReach()
    {
        using var server = new LoopbackWebServer();
        var service = new WebPageRetrievalService(new HTMLParser());

        var exception = await Assert.ThrowsAsync<WebPageUnreachableException>(() => service.RetrieveAsync(server.Address("/hangup"), Options()));

        using (Assert.EnterMultipleScope())
        {
            Assert.That(exception!.Message, Does.StartWith("Loading the web page failed:"), "The model reads what it has always read.");
            Assert.That(exception.Reason, Does.Contain("ResponseEnded"), "The log names why, which the message of the request leaves out.");
            Assert.That(exception, Is.InstanceOf<InvalidOperationException>(), "Whatever handles every failed page alike keeps doing so.");
        }
    }

    [Test]
    public async Task AServerWhichClosesTheConnectionInTheMiddleOfThePageIsOutOfReach()
    {
        //
        // The body is read after the request has returned, so the client throws an IOException
        // instead of an HttpRequestException here:
        //
        using var server = new LoopbackWebServer();
        var service = new WebPageRetrievalService(new HTMLParser());

        var exception = await Assert.ThrowsAsync<WebPageUnreachableException>(() => service.RetrieveAsync(server.Address("/cut"), Options()));

        Assert.That(exception!.Message, Does.StartWith("Loading the web page failed:"));
    }

    private static WebPageRetrievalOptions Options() => new()
    {
        TimeoutSeconds = 10,
        TargetChosenByUser = true,
    };
}