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
            Assert.That(refusal.Message, Does.StartWith("arXiv refused access. AI Studio sends no further requests there until "));
            Assert.That(refusalWithoutARequest.Message, Is.EqualTo(refusal.Message), "Nobody sees another time while the pause lasts.");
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
            Assert.That(refusal.Message, Does.StartWith("arXiv accepts no further requests until "));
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

    [TestCase("arxiv:2305.06983", "arxiv:2305.06983v2")]
    [TestCase("https://arxiv.org/pdf/2305.06983v2", "arxiv:2305.06983v2")]
    public async Task APaperWhichASearchFoundTakesNoFurtherRequest(string reference, string expectedId)
    {
        var server = FakeArxivServer.Answering(ArxivFixtures.Search);
        var database = this.CreateDatabase(server);
        await this.SearchAsync(database, QUERY);
        var paper = await this.FindAsync(database, reference);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(paper!.Id, Is.EqualTo(expectedId));
            Assert.That(paper.Title, Is.EqualTo("Active Retrieval Augmented Generation"));
            Assert.That(server.Requests, Has.Count.EqualTo(1));
        }
    }

    [TestCase("arxiv:hep-th/9711200", "hep-th/9711200", "arxiv:hep-th/9711200v3")]
    [TestCase("arxiv:hep-th/9711200v3", "hep-th/9711200", "arxiv:hep-th/9711200v3")]
    [TestCase("arxiv:hep-th/9711200v1", "hep-th/9711200", "arxiv:hep-th/9711200v1", Description = "The API fails for an old ID with a version, so it is asked for the latest one.")]
    [TestCase("arxiv:hep-th/9711200v4", "hep-th/9711200", null, Description = "There is no such version yet.")]
    [TestCase("arxiv:2305.06983v1", "2305.06983v1", null, Description = "The answer describes another paper.")]
    public async Task APaperIsFoundByItsId(string reference, string expectedIdList, string? expectedId)
    {
        var server = FakeArxivServer.Answering(ArxivFixtures.PaperWithJournal);
        var paper = await this.FindAsync(this.CreateDatabase(server), reference);
        var parameters = HttpUtility.ParseQueryString(server.Requests.Single().Query);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(parameters["id_list"], Is.EqualTo(expectedIdList));
            Assert.That(parameters["max_results"], Is.EqualTo("1"));
            Assert.That(paper?.Id, Is.EqualTo(expectedId));
            Assert.That(paper?.Address, Is.EqualTo(expectedId?.Replace("arxiv:", "https://arxiv.org/abs/")));
        }
    }

    [Test]
    public async Task AnAnswerAboutACertainVersionDoesNotTellTheLatestOne()
    {
        // The fixture tells nothing about later versions, as an answer to a request for a certain one:
        var server = FakeArxivServer.Answering(ArxivFixtures.Search);
        var database = this.CreateDatabase(server);
        await this.FindAsync(database, "arxiv:2305.06983v2");
        this.clock.Advance(TimeSpan.FromSeconds(3));
        await this.FindAsync(database, "arxiv:2305.06983v2");
        var requestsForTheSameVersion = server.Requests.Count;
        await this.FindAsync(database, "arxiv:2305.06983");

        using (Assert.EnterMultipleScope())
        {
            Assert.That(requestsForTheSameVersion, Is.EqualTo(1));
            Assert.That(server.Requests, Has.Count.EqualTo(2));
        }
    }

    [Test]
    public async Task AnUnknownPaperIsNoError() => Assert.That(await this.FindAsync(this.CreateDatabase(FakeArxivServer.Answering(ArxivFixtures.NothingFound)), "arxiv:2305.06983v9"), Is.Null);

    [Test]
    public void APaperIsKnownUnderAllItsAddresses()
    {
        var database = this.CreateDatabase(FakeArxivServer.Answering(string.Empty));
        var withVersion = database.FindReference("arxiv:hep-th/9711200v3")!;
        var withoutVersion = database.FindReference("https://arxiv.org/html/2305.06983")!;

        using (Assert.EnterMultipleScope())
        {
            Assert.That(database.FindReference("doi:10.1000/1"), Is.Null);
            Assert.That(withVersion.Version, Is.EqualTo(3));
            Assert.That(withVersion.IdOfAllVersions, Is.EqualTo("arxiv:hep-th/9711200"));
            Assert.That(withVersion.Address, Is.EqualTo("https://arxiv.org/abs/hep-th/9711200v3"));
            Assert.That(withVersion.SharedAddresses, Has.Count.EqualTo(8));
            Assert.That(withVersion.SharedAddresses, Does.Contain(new Uri("https://arxiv.org/pdf/hep-th/9711200")).And.Contain(new Uri("https://arxiv.org/pdf/hep-th/9711200v3.pdf")));
            Assert.That(withoutVersion.Version, Is.Null);
            Assert.That(withoutVersion.IdOfAllVersions, Is.EqualTo(withoutVersion.Id));
            Assert.That(withoutVersion.SharedAddresses, Is.EqualTo(new[] { "abs/2305.06983", "pdf/2305.06983", "pdf/2305.06983.pdf", "html/2305.06983" }.Select(path => new Uri($"https://arxiv.org/{path}"))));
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

    private ArxivDatabase CreateDatabase(FakeArxivServer server) => new(server.CreateHttpClient, (_, _, _) => throw new AssertionException("These tests load no paper."), this.clock, NullLogger<ArxivDatabase>.Instance);

    private Task<PublicationSearchResult> SearchAsync(ArxivDatabase database, PublicationQuery query) => database.SearchAsync(query, this.progress.Add, CancellationToken.None);

    private Task<Publication?> FindAsync(ArxivDatabase database, string reference) => database.FindPublicationAsync(database.FindReference(reference)!, this.progress.Add, CancellationToken.None);

    private async Task<ScholarlyDatabaseException> FailureOfAsync(ArxivDatabase database) => (await Assert.ThrowsAsync<ScholarlyDatabaseException>(() => this.SearchAsync(database, QUERY)))!;
}