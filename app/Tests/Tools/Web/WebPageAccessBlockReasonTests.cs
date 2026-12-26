using AIStudio.Provider;
using AIStudio.Tests.Tools.ToolCalling;
using AIStudio.Tools;
using AIStudio.Tools.Web;

namespace AIStudio.Tests.Tools.Web;

/// <summary>
/// Checks what the user reads when AI Studio refuses to load a web page for the AI.
/// </summary>
/// <remarks>
/// The HTTP client reads the trusted root certificates from the settings through the application's service provider, which
/// ToolRegistryTestBase fills for each test.
/// </remarks>
[TestFixture]
[NonParallelizable]
public sealed class WebPageAccessBlockReasonTests : ToolRegistryTestBase
{
    [TestCase("http://localhost/report", WebPageAccessBlockReason.LOCAL_HOST_NAME, "leads to this computer")]
    [TestCase("http://127.0.0.1/report", WebPageAccessBlockReason.NEVER_ALLOWED_ADDRESS, "leads to this computer or to a part of the network which holds no web pages")]
    [TestCase("http://169.254.169.254/report", WebPageAccessBlockReason.NEVER_ALLOWED_ADDRESS, "leads to this computer or to a part of the network which holds no web pages")]
    [TestCase("http://192.168.0.7/report", WebPageAccessBlockReason.PRIVATE_HOST_NOT_ALLOWED, "lies in a private network")]
    public async Task ARefusedAddressIsExplainedWithoutNamingIt(string url, WebPageAccessBlockReason expectedReason, string expectedText)
    {
        var address = new Uri(url);

        var exception = await RefusalOfAsync(address, new WebPageRetrievalOptions { TimeoutSeconds = 5, ProviderConfidence = ConfidenceLevel.HIGH });

        using (Assert.EnterMultipleScope())
        {
            Assert.That(exception.Reason, Is.EqualTo(expectedReason));
            Assert.That(exception.Reason.Explanation, Does.Contain(expectedText).And.Not.Contain(address.Host));
        }
    }

    [Test]
    public async Task APrivatePageNeedsAProviderTheUserTrustsHighly()
    {
        var exception = await RefusalOfAsync(new Uri("http://192.168.0.7/report"), new WebPageRetrievalOptions { TimeoutSeconds = 5, ProviderConfidence = ConfidenceLevel.MEDIUM, IsPrivateHostAllowed = _ => true });

        using (Assert.EnterMultipleScope())
        {
            Assert.That(exception.Reason, Is.EqualTo(WebPageAccessBlockReason.INSUFFICIENT_PROVIDER_CONFIDENCE));
            Assert.That(exception.Reason.Explanation, Is.EqualTo("The web page was not loaded because private or VPN web pages require a High-confidence provider."));
        }
    }

    [Test]
    public void EveryReasonHasAnExplanation([Values] WebPageAccessBlockReason reason) => Assert.That(reason.Explanation, Is.Not.Empty.And.EndsWith("."));

    /// <summary>
    /// Every address here is refused before AI Studio connects to it, so the test sends nothing.
    /// </summary>
    private static async Task<WebPageAccessBlockedException> RefusalOfAsync(Uri url, WebPageRetrievalOptions options) => (await Assert.ThrowsAsync<WebPageAccessBlockedException>(() => new WebPageRetrievalService(new HTMLParser()).RetrieveAsync(url, options)))!;
}