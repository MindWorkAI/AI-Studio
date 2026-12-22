using AIStudio.Chat;
using AIStudio.Tests.Tools.ToolCalling;
using AIStudio.Tools.PluginSystem.Assistants;
using AIStudio.Tools.PluginSystem.Assistants.DataModel;

using Microsoft.Extensions.Logging.Abstractions;

namespace AIStudio.Tests.Tools.PluginSystem;

/// <summary>
/// Checks that the pictures of assistant plugins reach the window embedded, since the window loads nothing from the web.
/// </summary>
/// <remarks>
/// The HTTP client reads the trusted root certificates from the settings through the application's service
/// provider, which ToolRegistryTestBase fills for each test.
/// </remarks>
[TestFixture]
[NonParallelizable]
public sealed class AssistantImageTests : ToolRegistryTestBase
{
    private static readonly byte[] PICTURE = [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A];

    [Test]
    public async Task APictureFromTheWebIsEmbedded()
    {
        using var server = new LoopbackWebServer(document: new("image/png", PICTURE));
        var image = new AssistantImage { Src = server.Address("/document.png").ToString() };

        Assert.That(image.WebAddress, Is.Not.Null);
        using (Assert.EnterMultipleScope())
        {
            Assert.That(image.ResolveSource(string.Empty), Is.Empty, "The window must never get the address of the picture.");
            Assert.That(await LoadAsync(image.WebAddress!), Is.EqualTo($"data:image/png;base64,{Convert.ToBase64String(PICTURE)}"));
        }
    }

    [TestCase("text/html; charset=utf-8")]
    [TestCase("application/octet-stream")]
    [TestCase("")]
    public async Task AnythingButAnImageIsLeftOut(string contentType)
    {
        using var server = new LoopbackWebServer(document: new(contentType, PICTURE));

        Assert.That(await LoadAsync(server.Address("/document")), Is.Empty);
    }

    [Test]
    public async Task APictureBeyondTheLimitIsLeftOut()
    {
        using var server = new LoopbackWebServer(document: new("image/png", new byte[ImageSourceExtensions.MAX_IMAGE_SIZE_BYTES + 1]));

        Assert.That(await LoadAsync(server.Address("/document.png")), Is.Empty);
    }

    [TestCase("/missing")]
    [TestCase("/hangup")]
    public async Task APictureTheServerDoesNotDeliverIsLeftOut(string path)
    {
        using var server = new LoopbackWebServer();

        Assert.That(await LoadAsync(server.Address(path)), Is.Empty);
    }

    [Test]
    public async Task ClosingTheAssistantEndsLoadingWithoutAnError()
    {
        using var server = new LoopbackWebServer(document: new("image/png", PICTURE, Parts: 2, PauseBetweenParts: TimeSpan.FromMinutes(1)));
        using var closing = new CancellationTokenSource(TimeSpan.FromMilliseconds(200));

        Assert.That(await AssistantWebImages.LoadAsync(server.Address("/document.png"), NullLogger.Instance, closing.Token), Is.Empty);
    }

    [TestCase("data:image/png;base64,iVBORw0KGgo=", "data:image/png;base64,iVBORw0KGgo=")]
    [TestCase("DATA:image/png;base64,iVBORw0KGgo=", "DATA:image/png;base64,iVBORw0KGgo=")]
    [TestCase("file:///etc/hosts", "")]
    [TestCase("//example.org/a.png", "")]
    [TestCase("assets/a.png", "")]
    [TestCase("plugin://assets/missing.png", "")]
    [TestCase("", "")]
    public void OnlyAnEmbeddedPictureIsShownAsItIs(string source, string expected)
    {
        var image = new AssistantImage { Src = source };

        using (Assert.EnterMultipleScope())
        {
            Assert.That(image.ResolveSource(TestContext.CurrentContext.WorkDirectory), Is.EqualTo(expected));
            Assert.That(image.WebAddress, Is.Null);
        }
    }

    private static Task<string> LoadAsync(Uri address) => AssistantWebImages.LoadAsync(address, NullLogger.Instance, CancellationToken.None);
}