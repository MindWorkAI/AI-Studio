using System.Collections.Concurrent;
using System.Net;

using AIStudio.Components;
using AIStudio.Tests.Tools.Mail;
using AIStudio.Tests.Tools.ToolCalling;
using AIStudio.Tools;
using AIStudio.Tools.Mail;

using Microsoft.Extensions.Logging.Abstractions;

using MudBlazor;

using static AIStudio.Tests.Components.AppComponentRenderer;
using static AIStudio.Tests.Components.MailViewerTests;

namespace AIStudio.Tests.Components;

/// <summary>
/// Checks that the viewer asks no web server for an image before the user wants it to.
/// </summary>
/// <remarks>
/// The HTTP client reads the trusted root certificates from the settings through the application's service provider, which
/// ToolRegistryTestBase fills for each test. MailWebImagesTests check which servers are asked at all.
/// </remarks>
[TestFixture]
[NonParallelizable]
public sealed class MailViewerWebImagesTests : ToolRegistryTestBase
{
    private const string WARNING = "The servers of these images learn that and when you opened this mail";

    private readonly ConcurrentQueue<string> askedAddresses = new();

    private AppComponentRenderer renderer = null!;

    /// <summary>
    /// How many of the next requests fail.
    /// </summary>
    private int failingRequests;

    [SetUp]
    public void CreateRenderer()
    {
        this.askedAddresses.Clear();
        this.failingRequests = 0;
        this.renderer = new(new(new HTMLParser(), NullLogger<MailWebImages>.Instance) { ResolveAddressesAsync = this.ResolveAsync });
    }

    [TearDown]
    public async Task DisposeRendererAsync() => await this.renderer.DisposeAsync();

    [Test]
    public async Task TheImagesFromTheWebAppearOnceTheUserAsksForThem()
    {
        using var server = new LoopbackWebServer(document: new("image/png", MailWebImagesTests.CreatePng()));
        await using var sync = await CreateSyncedAsync(CreateHtmlMessage($"""<p>Übersicht 日本</p><img src="{MailWebImagesTests.PublicAddress(server, "/document")}" alt="Umsatz">"""));

        var htmlBefore = await this.RenderAsync(sync, "Rundbrief");
        var requestsBefore = server.Requests;
        var html = await this.RenderAsync(sync, "Rundbrief", () => this.SwitchAsync(0, isOn: true));
        using (Assert.EnterMultipleScope())
        {
            Assert.That(TextOf(htmlBefore), Does.Contain("Show the images from the web (1)").And.Contain(WARNING));
            Assert.That(htmlBefore, Does.Not.Contain("<img").And.Not.Contain("images.example.net"));
            Assert.That(requestsBefore, Is.Empty);

            Assert.That(ImageAddresses(html), Is.EqualTo(new[] { $"data:image/png;base64,{Convert.ToBase64String(MailWebImagesTests.CreatePng())}" }));
            Assert.That(TextOf(html), Does.Not.Contain(WARNING).And.Not.Contain("Some images are missing."));
            Assert.That(html, Does.Not.Contain("images.example.net"));
            Assert.That(server.Requests, Has.Count.EqualTo(1));
        }
    }

    /// <remarks>
    /// The mail tries every way to load an image from the web: in elements, attributes, styles, and as Markdown in its text.
    /// </remarks>
    [Test]
    public async Task OnlyTheImagesAReaderSeesAreAskedFor()
    {
        this.failingRequests = int.MaxValue;
        await using var sync = await CreateSyncedAsync(MailFixtures.Load("images-and-attachments.eml"));
        var html = await this.RenderAsync(sync, "Ja\u0308hrlicher Bericht – grüße 한", async () =>
        {
            await this.SwitchAsync(0, isOn: true);
            Assert.That(this.askedAddresses, Is.Empty, "The images which came with the mail ask nobody else.");

            await this.SwitchAsync(1, isOn: true);
        });

        using (Assert.EnterMultipleScope())
        {
            Assert.That(this.askedAddresses, Has.Count.EqualTo(2).And.All.StartsWith("https://images.example.net/"));
            Assert.That(ImageAddresses(html), Has.Count.EqualTo(3).And.All.StartsWith("data:image/"), "The images which came with the mail stay.");
            Assert.That(TextOf(html), Does.Contain("Not loaded from the web, e.g., since a server did not answer or no longer has the image: 2"));
        }
    }

    [Test]
    public async Task EachSwitchHasItsOwnImages()
    {
        using var server = new LoopbackWebServer(document: new("image/png", MailWebImagesTests.CreatePng()));
        await using var sync = await CreateSyncedAsync(CreateHtmlMessage($"""<img src="data:image/gif;base64,R0lGODlhAQABAA" alt=""><p>Text</p><img src="{MailWebImagesTests.PublicAddress(server, "/document")}" alt="">"""));
        var html = await this.RenderAsync(sync, "Rundbrief", async () =>
        {
            await this.SwitchAsync(1, isOn: true);
            await this.SwitchAsync(0, isOn: true);
            await this.SwitchAsync(0, isOn: false);
            await this.SwitchAsync(1, isOn: false);
            await this.SwitchAsync(1, isOn: true);
        });

        using (Assert.EnterMultipleScope())
        {
            Assert.That(ImageAddresses(html), Has.Count.EqualTo(1).And.All.StartsWith("data:image/png"));
            Assert.That(server.Requests, Has.Count.EqualTo(1), "An image which is there is not asked for again.");
        }
    }

    [Test]
    public async Task AnImageWhichDidNotArriveCanBeAskedForAgain()
    {
        this.failingRequests = 1;
        using var server = new LoopbackWebServer(document: new("image/png", MailWebImagesTests.CreatePng()));
        await using var sync = await CreateSyncedAsync(CreateHtmlMessage($"""<p>Text</p><img src="{MailWebImagesTests.PublicAddress(server, "/document")}" alt="">"""));
        var html = await this.RenderAsync(sync, "Rundbrief", async () =>
        {
            await this.SwitchAsync(0, isOn: true);
            await this.renderer.Find<MudButton>()[^1].OnClick.InvokeAsync(new());
        });

        using (Assert.EnterMultipleScope())
        {
            Assert.That(ImageAddresses(html), Has.Count.EqualTo(1));
            Assert.That(TextOf(html), Does.Not.Contain("Try again"));
        }
    }

    [Test]
    public async Task ImagesOnInternalServersAreCounted()
    {
        await using var sync = await CreateSyncedAsync(CreateHtmlMessage("""<p>Text</p><img src="http://10.0.0.7/a.png" alt=""><img src="http://localhost/b.png" alt="">"""));
        var text = TextOf(await this.RenderAsync(sync, "Rundbrief", () => this.SwitchAsync(0, isOn: true)));
        Assert.That(text, Does.Contain("On servers of an internal network, which AI Studio never asks for the images of a mail: 2").And.Not.Contain("Try again"));
    }

    private async Task<string> RenderAsync(MailboxSync sync, string subject, Func<Task>? useAsync = null)
    {
        var loader = new MailViewLoader(new SyncedMailboxAccess(sync), sync.Store.Client, MailboxSync.MAILBOX_ID, (await sync.GetStoredMailAsync(subject)).MailId);
        return await this.renderer.RenderAsync<MailViewer>(new() { [nameof(MailViewer.Loader)] = loader }, useAsync ?? (static () => Task.CompletedTask));
    }

    private Task SwitchAsync(int number, bool isOn) => this.renderer.Find<MudSwitch<bool>>()[number].ValueChanged.InvokeAsync(isOn);

    private Task<IReadOnlyList<IPAddress>> ResolveAsync(Uri address, CancellationToken token)
    {
        this.askedAddresses.Enqueue(address.ToString());
        return Interlocked.Decrement(ref this.failingRequests) >= 0
            ? throw new HttpRequestException("The server of the test does not answer.")
            : MailWebImagesTests.ResolveAsync(address, token);
    }
}