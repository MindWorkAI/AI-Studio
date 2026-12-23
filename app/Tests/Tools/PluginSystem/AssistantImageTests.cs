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

    [TestCase("plugin://assets/größe 日本.png", true)]
    [TestCase("plugin:///assets/größe 日本.png", true)]
    [TestCase(@"plugin://assets\größe 日本.png", true)]
    [TestCase("plugin://assets/./größe 日本.png", true)]
    [TestCase("plugin://../outside.png", false)]
    [TestCase("plugin://assets/../../outside.png", false)]
    [TestCase(@"plugin://assets\..\..\outside.png", false)]
    [TestCase("plugin://../plugin-2/other.png", false, Description = "The name of the other directory starts with the one of the plugin.")]
    public void APluginShowsOnlyItsOwnPictures(string source, bool isShown)
    {
        using var folder = new PluginFolder();
        var image = new AssistantImage { Src = source };

        Assert.That(image.ResolveSource(folder.PluginPath), Is.EqualTo(isShown ? $"data:image/png;base64,{Convert.ToBase64String(PICTURE)}" : string.Empty));
    }

    [Test]
    public void ALinkOutOfThePluginShowsNothing()
    {
        using var folder = new PluginFolder();
        try
        {
            File.CreateSymbolicLink(Path.Join(folder.PluginPath, "link.png"), Path.Join(folder.Root, "outside.png"));
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            Assert.Ignore($"This computer does not let the test create a symbolic link: {exception.Message}");
        }

        Assert.That(new AssistantImage { Src = "plugin://link.png" }.ResolveSource(folder.PluginPath), Is.Empty);
    }

    private static Task<string> LoadAsync(Uri address) => AssistantWebImages.LoadAsync(address, NullLogger.Instance, CancellationToken.None);

    /// <summary>
    /// The directory of a plugin with a picture, next to pictures which do not belong to it.
    /// </summary>
    private sealed class PluginFolder : IDisposable
    {
        public PluginFolder()
        {
            this.Root = Path.Join(Path.GetTempPath(), $"ai-studio-plugin-images-{Guid.NewGuid():N}");
            this.PluginPath = Path.Join(this.Root, "plugin");
            Directory.CreateDirectory(Path.Join(this.PluginPath, "assets"));
            Directory.CreateDirectory(Path.Join(this.Root, "plugin-2"));
            File.WriteAllBytes(Path.Join(this.PluginPath, "assets", "größe 日本.png"), PICTURE);
            File.WriteAllBytes(Path.Join(this.Root, "outside.png"), PICTURE);
            File.WriteAllBytes(Path.Join(this.Root, "plugin-2", "other.png"), PICTURE);
        }

        public string Root { get; }

        public string PluginPath { get; }

        public void Dispose() => Directory.Delete(this.Root, true);
    }
}