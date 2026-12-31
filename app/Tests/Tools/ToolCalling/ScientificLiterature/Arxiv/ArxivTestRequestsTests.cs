using System.Net;

using AIStudio.Tests.Tools.Web;
using AIStudio.Tools.ToolCallingSystem;
using AIStudio.Tools.ToolCallingSystem.ToolCallingImplementations.ScientificLiterature;
using AIStudio.Tools.ToolCallingSystem.ToolCallingImplementations.ScientificLiterature.Arxiv;
using AIStudio.Tools.Web;

using Microsoft.Extensions.Logging.Abstractions;

namespace AIStudio.Tests.Tools.ToolCalling.ScientificLiterature.Arxiv;

/// <summary>
/// Checks what the button in the settings asks arXiv, and what it says about both servers.
/// </summary>
[TestFixture]
public sealed class ArxivTestRequestsTests
{
    private const string SEARCH_ADDRESS = "https://export.arxiv.org/api/query?search_query=au:einstein&max_results=1";
    private const string PAPER_ADDRESS = "https://arxiv.org/html/2305.06983v2";

    private static readonly IReadOnlyDictionary<string, string> NO_SETTINGS = new Dictionary<string, string>();

    private readonly ManualClock clock = new();
    private readonly List<ToolProgress> progress = [];
    private readonly List<Uri> paperRequests = [];
    private readonly List<WebPageRetrievalOptions> options = [];

    [SetUp]
    public void ForgetEverything()
    {
        this.progress.Clear();
        this.paperRequests.Clear();
        this.options.Clear();
    }

    [TestCase(true, true)]
    [TestCase(true, false)]
    [TestCase(false, true)]
    [TestCase(false, false)]
    public async Task EachServerIsReportedOnItsOwn(bool isSearchReachable, bool isPaperReachable)
    {
        var server = isSearchReachable ? FakeArxivServer.Answering(ArxivFixtures.Search) : new FakeArxivServer(_ => throw new HttpRequestException("No such host is known."));
        var database = this.CreateDatabase(server, () => isPaperReachable ? null : new WebPageUnreachableException("No such host.", new HttpRequestException(HttpRequestError.NameResolutionError)));
        var result = await this.TestAsync(database);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(result.PostponedBecause, Is.Empty);
            Assert.That(result.Checks, Is.EqualTo(new ToolBackendCheck[]
            {
                new() { Part = ToolBackendPart.SEARCH, Server = "export.arxiv.org", Outcome = OutcomeOf(isSearchReachable) },
                new() { Part = ToolBackendPart.FULL_TEXTS, Server = "arxiv.org", Outcome = OutcomeOf(isPaperReachable) },
            }));
            Assert.That(server.Requests.Select(address => address.AbsoluteUri), Is.EqualTo(new[] { SEARCH_ADDRESS }));
            Assert.That(this.paperRequests.Select(address => address.AbsoluteUri), Is.EqualTo(new[] { PAPER_ADDRESS }));
            Assert.That(this.progress.Single().Phase, Is.EqualTo("Waiting, since arXiv allows only one request every three seconds"));
        }
    }

    [Test]
    public async Task NothingOfAPaperIsLoadedAndNoRedirectLeadsElsewhere()
    {
        await this.TestAsync(this.CreateDatabase(FakeArxivServer.Answering(ArxivFixtures.Search)));
        var paperOptions = this.options.Single();

        using (Assert.EnterMultipleScope())
        {
            Assert.That(paperOptions.OnlyHeaders, Is.True);
            Assert.That(paperOptions.TimeoutSeconds, Is.EqualTo(ScholarlyBackendTest.REQUEST_TIMEOUT.TotalSeconds));
            Assert.That(paperOptions.IsTargetAllowed!(new Uri("https://example.org/")), Is.False);
        }
    }

    [Test]
    public async Task AnAnswerKeptFromBeforeProvesNothing()
    {
        var server = FakeArxivServer.Answering(ArxivFixtures.Search);
        var database = this.CreateDatabase(server);
        await this.TestAsync(database);
        this.clock.Advance(TimeSpan.FromSeconds(3));
        await this.TestAsync(database);

        Assert.That(server.Requests, Has.Count.EqualTo(2));
    }

    [Test]
    public async Task AnAnswerWithoutAPaperIsNoSearch()
    {
        var result = await this.TestAsync(this.CreateDatabase(FakeArxivServer.Answering(ArxivFixtures.NothingFound)));

        Assert.That(result.Checks[0].Outcome, Is.EqualTo(ToolBackendCheckOutcome.ERROR), "A page of the network may have answered in place of arXiv.");
    }

    [Test]
    public async Task AMissingPaperOrARedirectElsewhereIsNoFullText()
    {
        var missing = await this.TestAsync(this.CreateDatabase(FakeArxivServer.Answering(ArxivFixtures.Search), () => ErrorOf(HttpStatusCode.NotFound)));
        var redirected = await this.TestAsync(this.CreateDatabase(FakeArxivServer.Answering(ArxivFixtures.Search), () => new WebPageAccessBlockedException("The address is not allowed.")));

        using (Assert.EnterMultipleScope())
        {
            Assert.That(missing.Checks[1].Outcome, Is.EqualTo(ToolBackendCheckOutcome.ERROR));
            Assert.That(redirected.Checks[1].Outcome, Is.EqualTo(ToolBackendCheckOutcome.ERROR));
        }
    }

    [Test]
    public async Task AfterARefusalOfTheSearchTheOtherServerIsLeftAlone()
    {
        var server = FakeArxivServer.Answering("Forbidden", HttpStatusCode.Forbidden);
        var database = this.CreateDatabase(server);
        var result = await this.TestWithoutWaitingAsync(database);
        var resultDuringThePause = await this.TestWithoutWaitingAsync(database);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(result.Checks, Is.Empty);
            Assert.That(result.PostponedBecause, Does.StartWith("arXiv refused access. AI Studio sends no further requests there until ").And.Contain("a filter in your network"));
            Assert.That(resultDuringThePause.PostponedBecause, Is.EqualTo(result.PostponedBecause));
            Assert.That(server.Requests, Has.Count.EqualTo(1));
            Assert.That(this.paperRequests, Is.Empty);
        }
    }

    [Test]
    public async Task ARefusalOfTheFullTextsPostponesTheWholeTest()
    {
        var result = await this.TestAsync(this.CreateDatabase(FakeArxivServer.Answering(ArxivFixtures.Search), () => ErrorOf(HttpStatusCode.TooManyRequests)));

        using (Assert.EnterMultipleScope())
        {
            Assert.That(result.Checks, Is.Empty, "Half a result would replace a whole one.");
            Assert.That(result.PostponedBecause, Does.StartWith("arXiv accepts no further requests until "));
        }
    }

    private static ToolBackendCheckOutcome OutcomeOf(bool isReachable) => isReachable ? ToolBackendCheckOutcome.AVAILABLE : ToolBackendCheckOutcome.UNREACHABLE;

    private static WebPageHttpErrorException ErrorOf(HttpStatusCode statusCode) => new("The server answered with an error.", statusCode, new HttpRequestException());

    private ArxivDatabase CreateDatabase(FakeArxivServer server, Func<Exception?>? getPaperFailure = null) => new(server.CreateHttpClient, (address, retrievalOptions, _) =>
    {
        this.paperRequests.Add(address);
        this.options.Add(retrievalOptions);
        return getPaperFailure?.Invoke() is { } failure ? Task.FromException<RetrievedWebPage>(failure) : Task.FromResult(HeadersOf(address));
    }, this.clock, NullLogger<ArxivDatabase>.Instance);

    private Task<ToolBackendTestResult> TestWithoutWaitingAsync(ArxivDatabase database) => database.TestAsync(NO_SETTINGS, this.progress.Add, CancellationToken.None);

    /// <summary>
    /// Runs a test and lets the three seconds between its requests pass.
    /// </summary>
    private async Task<ToolBackendTestResult> TestAsync(ArxivDatabase database)
    {
        var test = this.TestWithoutWaitingAsync(database);
        this.clock.WaitForTimer(TimeSpan.FromSeconds(3));
        this.clock.Advance(TimeSpan.FromSeconds(3));
        return await test;
    }

    private static RetrievedWebPage HeadersOf(Uri address) => new()
    {
        Page = new() { RequestedUrl = address, FinalUrl = address, ContentType = "text/html", Body = string.Empty },
        ContentKind = WebContentKind.HTML_PAGE,
        ExtractedPage = new()
        {
            Title = string.Empty,
            Description = string.Empty,
            Authors = [],
            PublishedTime = string.Empty,
            ModifiedTime = string.Empty,
            Language = string.Empty,
            SiteName = string.Empty,
            CanonicalUrl = null,
            Markdown = string.Empty,
            Outline = [],
        },
        RetrievedAtUtc = DateTimeOffset.UnixEpoch,
    };
}