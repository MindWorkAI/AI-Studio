using System.Net;

using AIStudio.Tests.Tools.ImageDescriptions;
using AIStudio.Tools.Services;

using Microsoft.Extensions.Logging.Abstractions;

namespace AIStudio.Tests.Tools;

/// <summary>
/// Checks what the user hears when AI Studio opens the file manager.
/// </summary>
/// <remarks>
/// Every place which shows a file or a folder goes this way, so a failure which stayed silent here would stay silent
/// everywhere: the user would click a button, and nothing would happen.
/// </remarks>
[TestFixture]
[NonParallelizable]
public sealed class ShowInFileManagerTests
{
    private static readonly string FOLDER = Path.Combine(Path.GetTempPath(), "Übersicht 日本");

    private FakeRuntime runtime = null!;
    private RustService rustService = null!;
    private NotificationCollector notifications = null!;

    [SetUp]
    public void StartRuntime()
    {
        this.runtime = new FakeRuntime(string.Empty);
        this.rustService = new RustService(this.runtime);
        this.rustService.SetLogger(NullLogger<RustService>.Instance);
        this.notifications = new NotificationCollector();
    }

    [TearDown]
    public void StopRuntime()
    {
        this.notifications.Dispose();
        this.rustService.Dispose();
        this.runtime.Dispose();
    }

    [Test]
    public async Task AFileManagerWhichOpensNeedsNoWords()
    {
        await this.rustService.ShowInFileManagerAsync(FOLDER);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(this.runtime.ShownPaths, Is.EqualTo(new[] { FOLDER }));
            Assert.That(this.notifications.Errors, Is.Empty);
        }
    }

    [Test]
    public async Task TheUserHearsTheReasonOfTheRuntimeOnce()
    {
        this.runtime.FileManagerAnswer = """{"success":false,"issue":"xdg-open failed to start"}""";
        await this.rustService.ShowInFileManagerAsync(FOLDER);

        Assert.That(this.notifications.Errors, Has.Count.EqualTo(1).And.One.Contains("xdg-open failed to start"));
    }

    /// <summary>
    /// The error always names a reason, also when the runtime gives none, answers with something else, or fails.
    /// </summary>
    [TestCase(HttpStatusCode.OK, """{"success":false,"issue":""}""")]
    [TestCase(HttpStatusCode.OK, "no JSON")]
    [TestCase(HttpStatusCode.InternalServerError, "")]
    public async Task AFailureWithoutAReasonStillReachesTheUser(HttpStatusCode status, string answer)
    {
        this.runtime.FileManagerStatus = status;
        this.runtime.FileManagerAnswer = answer;
        await this.rustService.ShowInFileManagerAsync(FOLDER);

        Assert.That(this.notifications.Errors, Has.Count.EqualTo(1));
        Assert.That(this.notifications.Errors[0].TrimEnd(), Does.Not.EndWith(":"));
    }

    [Test]
    public async Task ARuntimeWhichCannotBeReachedReachesTheUserAsAnError()
    {
        using var unreachable = new RustService(new UnreachableRuntime());
        unreachable.SetLogger(NullLogger<RustService>.Instance);
        await unreachable.ShowInFileManagerAsync(FOLDER);

        Assert.That(this.notifications.Errors, Has.Count.EqualTo(1));
    }

    private sealed class UnreachableRuntime : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) => throw new HttpRequestException("Connection refused");
    }
}