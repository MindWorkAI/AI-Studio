using System.Net;
using System.Net.Http.Headers;
using System.Text;

using AIStudio.Tests.Tools.Web;
using AIStudio.Tools.ToolCallingSystem;
using AIStudio.Tools.ToolCallingSystem.ToolCallingImplementations;
using AIStudio.Tools.ToolCallingSystem.ToolCallingImplementations.ScientificLiterature;
using AIStudio.Tools.ToolCallingSystem.ToolCallingImplementations.ScientificLiterature.Arxiv;
using AIStudio.Tools.Web;

using Microsoft.Extensions.Logging.Abstractions;

namespace AIStudio.Tests.Tools.ToolCalling.ScientificLiterature.Arxiv;

/// <summary>
/// Checks which version of a paper AI Studio loads from arXiv, and what it does when there is none.
/// </summary>
[TestFixture]
public sealed class ArxivFullTextTests
{
    private const string HTML_ADDRESS = "https://arxiv.org/html/2401.01234v2";

    private const string PDF_ADDRESS = "https://arxiv.org/pdf/2401.01234v2";

    private const long MAX_BYTES = 20 * 1024 * 1024;

    private static readonly WebDocumentSettings DOCUMENTS = new(DocumentAccess.UNRESTRICTED, MAX_BYTES);

    private static readonly Publication PAPER = new()
    {
        Id = "arxiv:2401.01234v2",
        Address = "https://arxiv.org/abs/2401.01234v2",
        Title = "Reading Before Answering",
        Authors = ["Ada Example"],
        Abstract = "A model which reads a paper before it answers makes fewer mistakes.",
    };

    /// <summary>
    /// The page of the paper, with enough text to count as one.
    /// </summary>
    private static readonly string LONG_PAGE = ArxivFixtures.PaperAsHtml.Replace("</article>", $"<p>{string.Concat(Enumerable.Repeat("The experiment was repeated. ", 100))}</p></article>");

    private readonly ManualClock clock = new();
    private readonly List<ToolProgress> progress = [];
    private readonly List<string> files = [];
    private readonly Dictionary<string, Func<RetrievedWebPage>> answers = [];
    private readonly List<string> requests = [];
    private readonly List<WebPageRetrievalOptions> options = [];

    [SetUp]
    public void ForgetEverything()
    {
        this.progress.Clear();
        this.answers.Clear();
        this.requests.Clear();
        this.options.Clear();
    }

    [TearDown]
    public void DeleteFiles()
    {
        this.files.ForEach(File.Delete);
        this.files.Clear();
    }

    [Test]
    public async Task TheHtmlVersionBecomesAFileInMarkdown()
    {
        this.answers[HTML_ADDRESS] = () => PageOf(LONG_PAGE);
        var fullText = await this.LoadAsync(DOCUMENTS);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(fullText.MissingBecause, Is.Null);
            Assert.That(fullText.FileExtension, Is.EqualTo(".md"));
            Assert.That(Path.GetExtension(fullText.FilePath), Is.EqualTo(".md"));
            Assert.That(fullText.License, Is.EqualTo("https://creativecommons.org/licenses/by/4.0/"));
            Assert.That(await File.ReadAllTextAsync(fullText.FilePath!), Does.Contain("## 2 Method").And.Contain("ä ß € é ø ş ł ж 日本 한"));
            Assert.That(this.requests, Is.EqualTo(new[] { HTML_ADDRESS }), "One request is enough.");
            Assert.That(this.progress.Select(step => step.Phase), Is.EqualTo(new[] { "Loading the paper from arXiv" }));
        }
    }

    [Test]
    public async Task WithoutAnHtmlVersionThePdfFileIsLoadedThreeSecondsLater()
    {
        this.answers[HTML_ADDRESS] = () => throw ErrorOf(HttpStatusCode.NotFound);
        this.answers[PDF_ADDRESS] = this.PdfFile;
        var loading = this.LoadAsync(DOCUMENTS);
        this.clock.WaitForTimer(TimeSpan.FromSeconds(3));
        var requestsBefore = this.requests.Count;
        this.clock.Advance(TimeSpan.FromSeconds(3));
        var fullText = await loading;

        using (Assert.EnterMultipleScope())
        {
            Assert.That(requestsBefore, Is.EqualTo(1));
            Assert.That(this.requests, Is.EqualTo(new[] { HTML_ADDRESS, PDF_ADDRESS }));
            Assert.That(fullText.FilePath, Is.EqualTo(this.files.Single()));
            Assert.That(fullText.FileExtension, Is.EqualTo(".pdf"));
            Assert.That(fullText.License, Is.Null, "Only the HTML version names it.");
            Assert.That(this.options[1].Documents, Has.Property(nameof(WebDocumentOptions.OnlyDownload)).True.And.Property(nameof(WebDocumentOptions.MaxBytes)).EqualTo(MAX_BYTES));
            Assert.That(this.progress[^1].Phase, Is.EqualTo("Waiting, since arXiv allows only one request every three seconds"));
        }
    }

    [Test]
    public async Task APageWhichIsNoPaperLeadsToThePdfFile([Values("too large", "too short", "another type")] string problem)
    {
        this.answers[HTML_ADDRESS] = problem switch
        {
            "too large" => () => throw new WebPageUnreachableException("The page is too large.", new HttpRequestException(HttpRequestError.ConfigurationLimitExceeded)),
            "another type" => () => throw new WebPageUnsupportedContentTypeException("The address holds an image."),

            _ => () => PageOf("<html><body><article class=\"ltx_document\"><p>Conversion failed.</p></article></body></html>"),
        };

        this.answers[PDF_ADDRESS] = this.PdfFile;
        var fullText = await this.LoadWithoutWaitingAsync(DOCUMENTS);

        Assert.That(fullText.FileExtension, Is.EqualTo(".pdf"));
    }

    [Test]
    public async Task WhoeverWantsThePdfFileGetsItWithoutAskingForTheHtmlVersion()
    {
        this.answers[PDF_ADDRESS] = this.PdfFile;
        var fullText = await this.LoadAsync(this.CreateDatabase(), DOCUMENTS, true);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(fullText.FileExtension, Is.EqualTo(".pdf"));
            Assert.That(this.requests, Is.EqualTo(new[] { PDF_ADDRESS }));
        }
    }

    [Test]
    public async Task APdfFileWhichIsTooLargeLeadsToTheHtmlVersion()
    {
        this.answers[PDF_ADDRESS] = () => throw new WebDocumentUnreadableException("The document is too large.");
        this.answers[HTML_ADDRESS] = () => PageOf(LONG_PAGE);
        var fullText = await this.LoadWithoutWaitingAsync(DOCUMENTS, true);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(fullText.FileExtension, Is.EqualTo(".md"));
            Assert.That(fullText.MissingBecause, Is.Null);
            Assert.That(this.requests, Is.EqualTo(new[] { PDF_ADDRESS, HTML_ADDRESS }));
        }
    }

    [Test]
    public async Task WithoutDocumentsThePdfFileIsNotEvenAskedFor()
    {
        this.answers[HTML_ADDRESS] = () => throw ErrorOf(HttpStatusCode.NotFound);
        var fullText = await this.LoadAsync(DOCUMENTS with { Access = DocumentAccess.OFF });

        using (Assert.EnterMultipleScope())
        {
            Assert.That(fullText.FilePath, Is.Null);
            Assert.That(fullText.MissingBecause, Is.EqualTo(FullTextMissingReason.DOCUMENTS_SWITCHED_OFF));
            Assert.That(this.requests, Is.EqualTo(new[] { HTML_ADDRESS }));
        }
    }

    [Test]
    public async Task APaperWithoutAnyVersionOrWithTooLargeAFileSaysSo()
    {
        this.answers[HTML_ADDRESS] = () => throw ErrorOf(HttpStatusCode.NotFound);
        this.answers[PDF_ADDRESS] = () => throw ErrorOf(HttpStatusCode.NotFound);
        var withdrawn = await this.LoadWithoutWaitingAsync(DOCUMENTS);
        this.answers[PDF_ADDRESS] = () => throw new WebDocumentUnreadableException("The document is too large.");
        var tooLarge = await this.LoadWithoutWaitingAsync(DOCUMENTS);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(withdrawn.MissingBecause, Is.EqualTo(FullTextMissingReason.NOT_OFFERED));
            Assert.That(tooLarge.MissingBecause, Is.EqualTo(FullTextMissingReason.TOO_LARGE));
        }
    }

    [Test]
    public async Task AfterARefusalNeitherThePdfFileNorAnythingElseIsAskedFor()
    {
        this.answers[HTML_ADDRESS] = () => throw ErrorOf(HttpStatusCode.Forbidden);
        var database = this.CreateDatabase();
        var refusal = await this.FailureOfAsync(database);
        var refusalWithoutARequest = await this.FailureOfAsync(database);
        var refusedSearch = await Assert.ThrowsAsync<ScholarlyDatabaseException>(() => database.SearchAsync(new() { Terms = ["reading"], Sort = PublicationSort.RELEVANCE, PageSize = 10 }, this.progress.Add, CancellationToken.None));

        using (Assert.EnterMultipleScope())
        {
            Assert.That(refusal.Failure, Is.EqualTo(ScholarlyDatabaseFailure.ACCESS_REFUSED));
            Assert.That(refusalWithoutARequest.Failure, Is.EqualTo(ScholarlyDatabaseFailure.ACCESS_REFUSED));
            Assert.That(refusedSearch!.Failure, Is.EqualTo(ScholarlyDatabaseFailure.ACCESS_REFUSED), "The API and the full texts share one gate.");
            Assert.That(this.requests, Has.Count.EqualTo(1));
        }
    }

    [Test]
    public async Task ArxivDecidesHowLongToWaitForAPaper()
    {
        this.answers[HTML_ADDRESS] = () => throw ErrorOf(HttpStatusCode.TooManyRequests, new RetryConditionHeaderValue(TimeSpan.FromMinutes(10)));
        var database = this.CreateDatabase();
        await this.FailureOfAsync(database);
        this.clock.Advance(TimeSpan.FromMinutes(9));
        var refusal = await this.FailureOfAsync(database);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(refusal.Failure, Is.EqualTo(ScholarlyDatabaseFailure.ASKED_TO_WAIT));
            Assert.That(this.requests, Has.Count.EqualTo(1));
        }
    }

    [Test]
    public async Task AFailureOfTheConnectionIsNamedInOurOwnWords()
    {
        this.answers[HTML_ADDRESS] = () => throw new WebPageTimeoutException("No answer from https://arxiv.org in time.");
        var timeout = await this.FailureOfAsync(this.CreateDatabase());
        this.answers[HTML_ADDRESS] = () => throw new WebPageUnreachableException("No such host.", new HttpRequestException(HttpRequestError.NameResolutionError));
        var unreachable = await this.FailureOfAsync(this.CreateDatabase());

        using (Assert.EnterMultipleScope())
        {
            Assert.That(timeout.Failure, Is.EqualTo(ScholarlyDatabaseFailure.TIMED_OUT));
            Assert.That(unreachable.Failure, Is.EqualTo(ScholarlyDatabaseFailure.UNREACHABLE));
            Assert.That(unreachable.Message, Is.EqualTo("arXiv could not be reached."));
        }
    }

    [TestCase("https://arxiv.org/pdf/2401.01234v2", true)]
    [TestCase("https://www.arxiv.org/pdf/2401.01234v2", true)]
    [TestCase("http://arxiv.org/pdf/2401.01234v2", false)]
    [TestCase("https://arxiv.org.example.org/pdf/2401.01234v2", false)]
    [TestCase("https://example.org/", false)]
    public async Task ARedirectLeadsNowhereElse(string address, bool isAllowed)
    {
        this.answers[HTML_ADDRESS] = () => PageOf(LONG_PAGE);
        await this.LoadAsync(DOCUMENTS);

        Assert.That(this.options.Single().IsTargetAllowed!(new Uri(address)), Is.EqualTo(isAllowed));
    }

    private ArxivDatabase CreateDatabase() => new(() => throw new AssertionException("These tests ask no API."), this.RetrieveAsync, this.clock, NullLogger<ArxivDatabase>.Instance);

    private Task<PaperFullText> LoadAsync(WebDocumentSettings documents) => this.LoadAsync(this.CreateDatabase(), documents);

    private async Task<PaperFullText> LoadAsync(ArxivDatabase database, WebDocumentSettings documents, bool wantsDocument = false)
    {
        var fullText = await database.LoadFullTextAsync(PAPER, wantsDocument, documents, this.progress.Add, CancellationToken.None);
        if (fullText.FilePath is { } filePath && !this.files.Contains(filePath))
            this.files.Add(filePath);

        return fullText;
    }

    private async Task<PaperFullText> LoadWithoutWaitingAsync(WebDocumentSettings documents, bool wantsDocument = false)
    {
        var loading = this.LoadAsync(this.CreateDatabase(), documents, wantsDocument);
        this.clock.WaitForTimer(TimeSpan.FromSeconds(3));
        this.clock.Advance(TimeSpan.FromSeconds(3));
        return await loading;
    }

    private async Task<ScholarlyDatabaseException> FailureOfAsync(ArxivDatabase database) => (await Assert.ThrowsAsync<ScholarlyDatabaseException>(() => this.LoadAsync(database, DOCUMENTS)))!;

    private Task<RetrievedWebPage> RetrieveAsync(Uri address, WebPageRetrievalOptions retrievalOptions, CancellationToken token)
    {
        this.requests.Add(address.AbsoluteUri);
        this.options.Add(retrievalOptions);
        return Task.FromResult(this.answers[address.AbsoluteUri]());
    }

    private RetrievedWebPage PdfFile()
    {
        var filePath = Path.GetTempFileName();
        File.WriteAllText(filePath, "%PDF-1.7", Encoding.ASCII);
        this.files.Add(filePath);
        return PageOf(string.Empty, filePath);
    }

    private static WebPageHttpErrorException ErrorOf(HttpStatusCode statusCode, RetryConditionHeaderValue? retryAfter = null) => new("The server answered with an error.", statusCode, new HttpRequestException(), retryAfter);

    private static RetrievedWebPage PageOf(string html, string? documentPath = null) => new()
    {
        Page = new() { RequestedUrl = new Uri(HTML_ADDRESS), FinalUrl = new Uri(HTML_ADDRESS), ContentType = documentPath is null ? "text/html" : "application/pdf", Body = html },
        ContentKind = documentPath is null ? WebContentKind.HTML_PAGE : WebContentKind.DOCUMENT,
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
        DocumentPath = documentPath,
    };
}