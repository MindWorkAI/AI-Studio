using System.Net;
using System.Net.Http.Headers;
using System.Web;

using AIStudio.Tests.Tools.Web;
using AIStudio.Tools.ToolCallingSystem;
using AIStudio.Tools.ToolCallingSystem.ToolCallingImplementations.ScientificLiterature;
using AIStudio.Tools.ToolCallingSystem.ToolCallingImplementations.ScientificLiterature.Arxiv;

using Microsoft.Extensions.Logging.Abstractions;

namespace AIStudio.Tests.Tools.ToolCalling.ScientificLiterature.Arxiv;

/// <summary>
/// Checks what AI Studio asks arXiv, how often it does, and what it makes of an error.
/// </summary>
/// <remarks>
/// arXiv locks out whoever sends too many requests, and all users behind the address of an organization with them.
/// </remarks>
[TestFixture]
public sealed class ArxivDatabaseTests
{
    private static readonly PublicationQuery QUERY = new()
    {
        Terms = ["active retrieval", "generation"],
        Sort = PublicationSort.RELEVANCE,
        PageSize = 10,
    };

    private readonly ManualClock clock = new();
    private readonly List<ToolProgress> progress = [];

    [SetUp]
    public void ForgetProgress() => this.progress.Clear();

    [Test]
    public async Task ASearchAsksTheHostForPrograms()
    {
        var server = FakeArxivServer.Answering(ArxivFixtures.Search);
        var result = await this.SearchAsync(this.CreateDatabase(server), QUERY with { Page = 3 });
        var address = server.Requests.Single();
        var parameters = HttpUtility.ParseQueryString(address.Query);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(result.Publications, Has.Count.EqualTo(3));
            Assert.That(address.GetLeftPart(UriPartial.Path), Is.EqualTo("https://export.arxiv.org/api/query"));
            Assert.That(parameters["search_query"], Is.EqualTo("all:\"active retrieval\" AND all:\"generation\""));
            Assert.That(parameters["sortBy"], Is.EqualTo("relevance"));
            Assert.That(parameters["sortOrder"], Is.EqualTo("descending"));
            Assert.That(parameters["start"], Is.EqualTo("20"));
            Assert.That(parameters["max_results"], Is.EqualTo("10"));
            Assert.That(this.progress, Is.Empty, "Nobody waits for the first request.");
        }
    }

    [Test]
    public void EveryConditionOfASearchIsTranslated()
    {
        var query = QUERY with { Author = "Jürgen Schmidhuber", FromYear = 2017, ToYear = 2019, Sort = PublicationSort.NEWEST };

        using (Assert.EnterMultipleScope())
        {
            Assert.That(ArxivQuery.BuildSearchQuery(query), Is.EqualTo("all:\"active retrieval\" AND all:\"generation\" AND au:\"Jürgen Schmidhuber\" AND submittedDate:[201701010000 TO 201912312359]"));
            Assert.That(ArxivQuery.BuildSearchQuery(QUERY with { ToYear = 2019 }), Does.EndWith(" AND submittedDate:[190001010000 TO 201912312359]"));
            Assert.That(ArxivQuery.BuildSearchQuery(QUERY with { FromYear = 2017 }), Does.EndWith(" AND submittedDate:[201701010000 TO 210012312359]"));
            Assert.That(ArxivQuery.Build(query), Does.Contain("&sortBy=submittedDate&").And.Contain("au%3A%22J%C3%BCrgen%20Schmidhuber%22"), "arXiv expects UTF-8.");
        }
    }

    [Test]
    public void ATermCannotLeaveItsQuotationMarks()
    {
        Assert.That(ArxivQuery.BuildSearchQuery(QUERY with { Terms = ["SU(2)", "a:b", @"\alpha", @"C\", "R&D#1"] }), Is.EqualTo("all:\"SU(2)\" AND all:\"a:b\" AND all:\"alpha\" AND all:\"C\" AND all:\"R&D#1\""));
    }

    [Test]
    public async Task TheSameSearchIsAskedOnceWithinHalfAnHour()
    {
        var server = FakeArxivServer.Answering(ArxivFixtures.Search);
        var database = this.CreateDatabase(server);
        var first = await this.SearchAsync(database, QUERY);
        this.clock.Advance(TimeSpan.FromMinutes(29));
        var second = await this.SearchAsync(database, QUERY);
        var requestsWithinHalfAnHour = server.Requests.Count;
        this.clock.Advance(TimeSpan.FromMinutes(2));
        await this.SearchAsync(database, QUERY);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(second, Is.SameAs(first));
            Assert.That(requestsWithinHalfAnHour, Is.EqualTo(1));
            Assert.That(server.Requests, Has.Count.EqualTo(2));
        }
    }

    [Test]
    public async Task OnlySoManyAnswersAreKept()
    {
        var server = FakeArxivServer.Answering(ArxivFixtures.NothingFound);
        var database = this.CreateDatabase(server);
        for (var page = 1; page <= ArxivApiClient.MAX_KEPT_ANSWERS + 1; page++)
        {
            await this.SearchAsync(database, QUERY with { Page = page });
            this.clock.Advance(TimeSpan.FromSeconds(3));
        }

        await this.SearchAsync(database, QUERY with { Page = 2 });
        var requestsForAKeptAnswer = server.Requests.Count;
        await this.SearchAsync(database, QUERY with { Page = 1 });

        using (Assert.EnterMultipleScope())
        {
            Assert.That(requestsForAKeptAnswer, Is.EqualTo(ArxivApiClient.MAX_KEPT_ANSWERS + 1));
            Assert.That(server.Requests, Has.Count.EqualTo(ArxivApiClient.MAX_KEPT_ANSWERS + 2), "The oldest answer had to go.");
        }
    }

    [Test]
    public async Task ASecondSearchWaitsThreeSecondsAndSaysSo()
    {
        var server = FakeArxivServer.Answering(ArxivFixtures.Search);
        var database = this.CreateDatabase(server);
        await this.SearchAsync(database, QUERY);
        var second = this.SearchAsync(database, QUERY with { Page = 2 });
        this.clock.WaitForTimer(TimeSpan.FromSeconds(3));
        var requestsBefore = server.Requests.Count;
        this.clock.Advance(TimeSpan.FromSeconds(3));
        await second;

        using (Assert.EnterMultipleScope())
        {
            Assert.That(requestsBefore, Is.EqualTo(1));
            Assert.That(server.Requests, Has.Count.EqualTo(2));
            Assert.That(this.progress.Single().Phase, Is.EqualTo("Waiting, since arXiv allows only one request every three seconds"));
        }
    }

    [Test]
    public async Task AfterARefusalNothingIsSentForAnHour()
    {
        var server = FakeArxivServer.Answering("Forbidden", HttpStatusCode.Forbidden);
        var database = this.CreateDatabase(server);
        var refusal = await this.FailureOfAsync(database);
        this.clock.Advance(TimeSpan.FromMinutes(30));
        var refusalWithoutARequest = await this.FailureOfAsync(database);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(refusal.Failure, Is.EqualTo(ScholarlyDatabaseFailure.ACCESS_REFUSED));
            Assert.That(refusal.Message, Is.EqualTo("arXiv refused access."));
            Assert.That(refusalWithoutARequest.Message, Does.StartWith("arXiv refused access. AI Studio sends no further requests there until "));
            Assert.That(server.Requests, Has.Count.EqualTo(1));
        }
    }

    [TestCase(HttpStatusCode.TooManyRequests)]
    [TestCase(HttpStatusCode.ServiceUnavailable)]
    public async Task ArxivDecidesHowLongToWait(HttpStatusCode statusCode)
    {
        var server = new FakeArxivServer(_ =>
        {
            var answer = FakeArxivServer.CreateAnswer("Rate exceeded.", statusCode);
            answer.Headers.RetryAfter = new RetryConditionHeaderValue(TimeSpan.FromMinutes(10));
            return answer;
        });

        var database = this.CreateDatabase(server);
        var refusal = await this.FailureOfAsync(database);
        var refusalWithoutARequest = await this.FailureOfAsync(database);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(refusal.Message, Is.EqualTo("arXiv accepts no further requests at the moment."));
            Assert.That(refusalWithoutARequest.Failure, Is.EqualTo(ScholarlyDatabaseFailure.ASKED_TO_WAIT));
            Assert.That(refusalWithoutARequest.Message, Does.StartWith("arXiv accepts no further requests until "));
            Assert.That(server.Requests, Has.Count.EqualTo(1));
        }
    }

    [TestCase(HttpStatusCode.InternalServerError)]
    [TestCase(HttpStatusCode.BadRequest)]
    [TestCase(HttpStatusCode.OK)]
    public async Task TheTextOfAnErrorStaysBehind(HttpStatusCode statusCode)
    {
        var failure = await this.FailureOfAsync(this.CreateDatabase(FakeArxivServer.Answering(ArxivFixtures.Error, statusCode)));

        using (Assert.EnterMultipleScope())
        {
            Assert.That(failure.Failure, Is.EqualTo(ScholarlyDatabaseFailure.ERROR));
            Assert.That(failure.Message, Is.EqualTo("arXiv could not process the request."));
        }
    }

    [Test]
    public async Task AFailedSearchIsNotKept()
    {
        var answers = new Queue<Func<HttpResponseMessage>>([() => throw new HttpRequestException("No such host is known."), () => FakeArxivServer.CreateAnswer(ArxivFixtures.Search)]);
        var database = this.CreateDatabase(new FakeArxivServer(_ => answers.Dequeue()()));
        var failure = await this.FailureOfAsync(database);
        this.clock.Advance(TimeSpan.FromSeconds(3));

        using (Assert.EnterMultipleScope())
        {
            Assert.That(failure.Message, Is.EqualTo("arXiv could not be reached."));
            Assert.That((await this.SearchAsync(database, QUERY)).TotalCount, Is.EqualTo(35));
        }
    }

    [Test]
    public async Task ACancelledSearchIsNoError()
    {
        using var cancellation = new CancellationTokenSource();
        await cancellation.CancelAsync();
        var database = this.CreateDatabase(FakeArxivServer.Answering(ArxivFixtures.Search));

        await Assert.ThrowsAsync(Is.InstanceOf<OperationCanceledException>(), () => database.SearchAsync(QUERY, this.progress.Add, cancellation.Token));
    }

    [Test]
    public void TheSettingsNeverReadAsIfArxivSupportedAIStudio()
    {
        var description = this.CreateDatabase(FakeArxivServer.Answering(string.Empty)).GetDescription();

        Assert.That(description, Does.Contain("AI Studio is not affiliated with arXiv.").And.Contain("Thank you to arXiv for use of its open access interoperability."), "The terms of use of arXiv ask for both.");
    }

    private ArxivDatabase CreateDatabase(FakeArxivServer server) => new(server.CreateHttpClient, this.clock, NullLogger<ArxivDatabase>.Instance);

    private Task<PublicationSearchResult> SearchAsync(ArxivDatabase database, PublicationQuery query) => database.SearchAsync(query, this.progress.Add, CancellationToken.None);

    private async Task<ScholarlyDatabaseException> FailureOfAsync(ArxivDatabase database) => (await Assert.ThrowsAsync<ScholarlyDatabaseException>(() => this.SearchAsync(database, QUERY)))!;
}