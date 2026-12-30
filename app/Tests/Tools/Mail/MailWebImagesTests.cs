using System.Net;

using AIStudio.Tests.Tools.ToolCalling;
using AIStudio.Tools;
using AIStudio.Tools.Mail;
using AIStudio.Tools.Web;

using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace AIStudio.Tests.Tools.Mail;

/// <summary>
/// Checks that the images of a mail are loaded from public web servers only.
/// </summary>
/// <remarks>
/// The server of a test runs on this computer, where no mail may lead to. The tests therefore take the host images.example.net for a
/// public one, and check every other address as the app does.<br/><br/>
/// The HTTP client reads the trusted root certificates from the settings through the application's service provider, which
/// ToolRegistryTestBase fills for each test, and the images pass through the temporary folder of AI Studio, which is one of their own here.
/// </remarks>
[TestFixture]
[NonParallelizable]
public sealed class MailWebImagesTests : ToolRegistryTestBase
{
    private static readonly HashSet<MailImageKind> WEB = [MailImageKind.WEB];

    private readonly WebImagesLog log = new();

    private string dataDirectory = string.Empty;

    [SetUp]
    public void CreateDataDirectory()
    {
        this.dataDirectory = Path.Join(Path.GetTempPath(), $"ai-studio-mail-images-{Guid.NewGuid():N}");
        Directory.CreateDirectory(this.dataDirectory);
        TemporaryFiles.Initialize(this.dataDirectory, NullLogger.Instance);
    }

    [TearDown]
    public void RestoreTheFolderOfTheTests()
    {
        TemporaryFiles.Initialize(TestHost.DATA_DIRECTORY, NullLogger.Instance);
        if (Directory.Exists(this.dataDirectory))
            Directory.Delete(this.dataDirectory, true);
    }

    [TestCase("image/png")]
    [TestCase("application/octet-stream")]
    [TestCase("text/html")]
    [TestCase("")]
    public async Task AnImageIsShownWhateverItsServerCallsIt(string contentType)
    {
        using var server = new LoopbackWebServer(document: new(contentType, CreatePng()));
        var images = CreateImages(PublicAddress(server, "/document.png?empfänger=日本"), PublicAddress(server, "/document"));
        await this.CreateLoader().LoadAsync(images, CancellationToken.None);
        using (Assert.EnterMultipleScope())
        {
            Assert.That(images.GetLoaded(WEB).Values.ToList(), Has.Count.EqualTo(2).And.All.StartsWith("data:image/png;base64,iVBORw0KGgo"));
            Assert.That(Directory.EnumerateFiles(Path.Join(this.dataDirectory, TemporaryFiles.FOLDER_NAME)), Is.Empty);
        }
    }

    [Test]
    public async Task APageIsNoImage()
    {
        using var server = new LoopbackWebServer(document: new("image/png", "<html><body>日本</body></html>"u8.ToArray()));
        var images = CreateImages(PublicAddress(server, "/document"));
        await this.CreateLoader().LoadAsync(images, CancellationToken.None);
        Assert.That(images.CountIssues(WEB, MailImageIssue.NOT_SUPPORTED), Is.EqualTo(1));
    }

    [Test]
    public async Task ATooLargeImageStaysAway()
    {
        using var server = new LoopbackWebServer(document: new("image/png", CreatePng(MailImages.MAX_IMAGE_BYTES + 1)));
        var images = CreateImages(PublicAddress(server, "/document"));
        await this.CreateLoader().LoadAsync(images, CancellationToken.None);
        Assert.That(images.CountIssues(WEB, MailImageIssue.TOO_LARGE), Is.EqualTo(1));
    }

    [TestCase("http://127.0.0.1:{0}/document")]
    [TestCase("http://127.1:{0}/document")]
    [TestCase("http://2130706433:{0}/document")]
    [TestCase("http://0x7f000001:{0}/document")]
    [TestCase("http://localhost:{0}/document")]
    [TestCase("http://bilder.localhost.:{0}/document")]
    [TestCase("http://[::1]:{0}/document")]
    [TestCase("http://[::ffff:127.0.0.1]:{0}/document")]
    [TestCase("http://0.0.0.0:{0}/document")]
    [TestCase("http://10.0.0.7:{0}/document")]
    [TestCase("https://172.16.4.2:{0}/document")]
    [TestCase("http://192.168.0.7:{0}/document")]
    [TestCase("http://169.254.169.254:{0}/document")]
    [TestCase("http://100.64.0.1:{0}/document")]
    [TestCase("http://[fd00::7]:{0}/document")]
    [TestCase("http://[64:ff9b::10.0.0.7]:{0}/document")]
    public async Task AnInternalServerIsNeverAsked(string addressFormat)
    {
        using var server = new LoopbackWebServer(document: new("image/png", CreatePng()));
        var images = CreateImages(string.Format(addressFormat, server.Port));
        await this.CreateLoader().LoadAsync(images, CancellationToken.None);
        using (Assert.EnterMultipleScope())
        {
            Assert.That(images.CountIssues(WEB, MailImageIssue.INTERNAL_SERVER), Is.EqualTo(1));
            Assert.That(images.GetLoaded(WEB), Is.Empty);
            Assert.That(server.Requests, Is.Empty);
        }
    }

    [Test]
    public async Task ARedirectDoesNotLeadToAnInternalServer()
    {
        using var internalServer = new LoopbackWebServer(document: new("image/png", CreatePng()));
        using var server = new LoopbackWebServer(internalServer.Address("/document").ToString());
        var images = CreateImages(PublicAddress(server, "/redirect"));
        await this.CreateLoader().LoadAsync(images, CancellationToken.None);
        using (Assert.EnterMultipleScope())
        {
            Assert.That(images.CountIssues(WEB, MailImageIssue.INTERNAL_SERVER), Is.EqualTo(1));
            Assert.That(server.Requests, Has.Count.EqualTo(1));
            Assert.That(internalServer.Requests, Is.Empty);
        }
    }

    [Test]
    public async Task AServerWithoutTheImageCanBeAskedAgainAndStaysOutOfTheLog()
    {
        using var server = new LoopbackWebServer(document: new("image/png", CreatePng()));
        var images = CreateImages(PublicAddress(server, "/missing"), PublicAddress(server, "/hangup"), PublicAddress(server, "/document"), "https://unknown.example.net/bild.png");
        await this.CreateLoader().LoadAsync(images, CancellationToken.None);
        var entry = this.log.Entries[^1];
        using (Assert.EnterMultipleScope())
        {
            Assert.That(images.GetLoaded(WEB), Has.Count.EqualTo(1));
            Assert.That(images.GetMissing(MailImageKind.WEB), Has.Count.EqualTo(3));
            Assert.That(entry.Message, Does.Contain("Asked for 4 images").And.Contain("Still missing: 3").And.Contain("HTTP 404 (1)").And.Contain("ResponseEnded (1)"));
            Assert.That(this.log.Entries.Select(logEntry => logEntry.Message), Has.None.Contains("example.net"));
            Assert.That(this.log.Entries.Select(logEntry => logEntry.Exception), Is.All.Null);
        }
    }

    [Test]
    public async Task OnlyAFewServersAreAskedAtOnce()
    {
        const int EXPECTED_AT_ONCE = 4;
        var active = 0;
        var mostActive = 0;
        var allAreActive = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var images = CreateImages([..Enumerable.Range(0, 12).Select(number => $"https://images.example.net/{number}.png")]);
        await this.CreateLoader(CountAsync).LoadAsync(images, CancellationToken.None);
        using (Assert.EnterMultipleScope())
        {
            Assert.That(mostActive, Is.EqualTo(EXPECTED_AT_ONCE));
            Assert.That(images.GetMissing(MailImageKind.WEB), Has.Count.EqualTo(12));
        }

        return;

        async Task<IReadOnlyList<IPAddress>> CountAsync(Uri address, CancellationToken token)
        {
            var current = Interlocked.Increment(ref active);
            InterlockedMax(ref mostActive, current);
            if (current == EXPECTED_AT_ONCE)
                allAreActive.TrySetResult();

            await allAreActive.Task.WaitAsync(token);
            Interlocked.Decrement(ref active);
            throw new WebPageUnreachableException("The host did not resolve.", null);
        }
    }

    [Test]
    public async Task NoServerIsAskedOnceTheTimeIsUpOrNothingMoreFits([Values] bool isTimeUp)
    {
        var wasAsked = false;
        var images = CreateImages([..Enumerable.Range(0, MailImages.MAX_IMAGES + 1).Select(number => $"https://images.example.net/{number}.png")]);
        if (!isTimeUp)
        {
            foreach (var image in images.GetMissing(MailImageKind.WEB).SkipLast(1))
                images.Add(image, CreatePng());
        }

        await this.CreateLoader(RememberAsync, isTimeUp ? TimeSpan.Zero : TimeSpan.FromMinutes(1)).LoadAsync(images, CancellationToken.None);
        using (Assert.EnterMultipleScope())
        {
            Assert.That(wasAsked, Is.False);
            Assert.That(images.GetMissing(MailImageKind.WEB), Has.Count.EqualTo(isTimeUp ? MailImages.MAX_IMAGES + 1 : 0));
            Assert.That(images.CountIssues(WEB, MailImageIssue.TOO_LARGE), Is.EqualTo(isTimeUp ? 0 : 1));
        }

        return;

        Task<IReadOnlyList<IPAddress>> RememberAsync(Uri address, CancellationToken token)
        {
            wasAsked = true;
            return Task.FromResult<IReadOnlyList<IPAddress>>([]);
        }
    }

    [Test]
    public async Task ClosingTheViewerStopsLoading()
    {
        using var closing = new CancellationTokenSource();
        var isAsked = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var loading = this.CreateLoader(WaitAsync).LoadAsync(CreateImages("https://images.example.net/bild.png"), closing.Token);
        await isAsked.Task;
        await closing.CancelAsync();
        await Assert.ThatAsync(() => loading, Throws.InstanceOf<OperationCanceledException>());

        return;

        async Task<IReadOnlyList<IPAddress>> WaitAsync(Uri address, CancellationToken token)
        {
            isAsked.TrySetResult();
            await Task.Delay(Timeout.InfiniteTimeSpan, token);
            return [];
        }
    }

    /// <summary>
    /// Takes the host images.example.net for a public one which this computer serves, and checks every other address as the app does.
    /// </summary>
    internal static Task<IReadOnlyList<IPAddress>> ResolveAsync(Uri address, CancellationToken token) => address.Host switch
    {
        "images.example.net" => Task.FromResult<IReadOnlyList<IPAddress>>([IPAddress.Loopback]),
        "unknown.example.net" => throw new WebPageUnreachableException($"The host '{address.Host}' could not be resolved.", null),

        _ => MailWebImages.ResolvePublicAddressesAsync(address, token),
    };

    /// <summary>
    /// The address of a file on the server of a test, on a host which the tests take for a public one, cf. ResolveAsync.
    /// </summary>
    internal static string PublicAddress(LoopbackWebServer server, string path) => $"http://images.example.net:{server.Port}{path}";

    /// <summary>
    /// The smallest content AI Studio takes for an image, or a longer one.
    /// </summary>
    internal static byte[] CreatePng(int length = 20)
    {
        var content = new byte[length];
        new byte[] { 0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A }.CopyTo(content, 0);
        return content;
    }

    private static MailImages CreateImages(params string[] addresses) => new(addresses.Select(address => new MailImageReference(MailImageKind.WEB, address)).ToList());

    private static void InterlockedMax(ref int target, int value)
    {
        int current;
        while ((current = Volatile.Read(ref target)) < value && Interlocked.CompareExchange(ref target, value, current) != current)
        {
        }
    }

    private MailWebImages CreateLoader(Func<Uri, CancellationToken, Task<IReadOnlyList<IPAddress>>>? resolveAsync = null, TimeSpan? timeLimit = null) => new(new HTMLParser(), this.log)
    {
        ResolveAddressesAsync = resolveAsync ?? ResolveAsync,
        TimeLimit = timeLimit ?? TimeSpan.FromMinutes(1),
    };

    /// <summary>
    /// Records what goes into the log.
    /// </summary>
    private sealed class WebImagesLog : LogRecorder, ILogger<MailWebImages>;
}