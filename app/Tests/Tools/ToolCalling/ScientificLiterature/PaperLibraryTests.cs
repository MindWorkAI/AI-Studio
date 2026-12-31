using AIStudio.Tests.Tools.Web;
using AIStudio.Tools.ToolCallingSystem.ToolCallingImplementations;
using AIStudio.Tools.ToolCallingSystem.ToolCallingImplementations.ScientificLiterature;

using Microsoft.Extensions.Logging.Abstractions;

namespace AIStudio.Tests.Tools.ToolCalling.ScientificLiterature;

/// <summary>
/// Checks that nobody asks a database for a paper which AI Studio already has.
/// </summary>
[TestFixture]
public sealed class PaperLibraryTests
{
    private static readonly TimeSpan A_DAY = TimeSpan.FromHours(ScholarlyDocumentCache.LATEST_VERSION_HOURS);

    private static readonly WebDocumentSettings DOCUMENTS = new(DocumentAccess.UNRESTRICTED, 1024 * 1024);

    private string folder = null!;
    private ManualClock clock = null!;
    private PaperLibrary library = null!;

    [SetUp]
    public void CreateLibrary()
    {
        this.folder = Directory.CreateTempSubdirectory("paper-library-").FullName;
        this.clock = new ManualClock();
        var cache = new ScholarlyDocumentCache(NullLogger<ScholarlyDocumentCache>.Instance, this.clock, () => ScholarlyDocumentCache.DirectoryIn(this.folder), 1024 * 1024);
        this.library = new PaperLibrary(cache, NullLogger<PaperLibrary>.Instance);
    }

    [TearDown]
    public void DeleteFolder() => Directory.Delete(this.folder, true);

    [Test]
    public async Task APaperWithAKnownVersionIsAskedForOnce()
    {
        var provider = new FakePaperProvider(this.folder) { Text = "ä ß € é ø ş ł ж 日本 한", License = "https://creativecommons.org/licenses/by/4.0/" };
        var first = await this.LoadAsync(provider, "paperbase:42v2");
        var second = await this.LoadAsync(provider, "https://paperbase.example.org/abs/42v2");

        using (Assert.EnterMultipleScope())
        {
            Assert.That(await File.ReadAllTextAsync(first!.FilePath!), Is.EqualTo("ä ß € é ø ş ł ж 日本 한"));
            Assert.That(second!.FilePath, Is.EqualTo(first.FilePath));
            Assert.That(second.Publication.Title, Is.EqualTo(FakePaperProvider.PAPER.Title));
            Assert.That(second.License, Is.EqualTo("https://creativecommons.org/licenses/by/4.0/"));
            Assert.That(provider.PublicationRequests, Is.EqualTo(1));
            Assert.That(provider.FullTextRequests, Is.EqualTo(1));
            Assert.That(Directory.GetFiles(this.folder), Is.Empty, "The download moved into the cache.");
        }
    }

    [Test]
    public async Task TheDatabaseIsAskedForTheLatestVersionOnceADay()
    {
        var provider = new FakePaperProvider(this.folder);
        var first = await this.LoadAsync(provider, "paperbase:42");
        this.clock.Advance(A_DAY - TimeSpan.FromMinutes(1));
        await this.LoadAsync(provider, "paperbase:42");
        var requestsOnTheFirstDay = provider.PublicationRequests;
        this.clock.Advance(TimeSpan.FromMinutes(2));
        await this.LoadAsync(provider, "paperbase:42");
        await this.LoadAsync(provider, "paperbase:42");

        using (Assert.EnterMultipleScope())
        {
            Assert.That(first!.Publication.Id, Is.EqualTo("paperbase:42v2"), "The next call names the version, so that it reads the same text.");
            Assert.That(first.MayBeOutdated, Is.False);
            Assert.That(requestsOnTheFirstDay, Is.EqualTo(1));
            Assert.That(provider.PublicationRequests, Is.EqualTo(2), "The second day counts from the last answer of the database.");
            Assert.That(provider.FullTextRequests, Is.EqualTo(1));
        }
    }

    [Test]
    public async Task ANewerVersionComesInOnTheNextDay()
    {
        var provider = new FakePaperProvider(this.folder);
        await this.LoadAsync(provider, "paperbase:42");
        provider.Paper = PaperOf("42v3");
        provider.Text = "The third version.";
        var onTheSameDay = await this.LoadAsync(provider, "paperbase:42");
        this.clock.Advance(A_DAY);
        var onTheNextDay = await this.LoadAsync(provider, "paperbase:42");

        using (Assert.EnterMultipleScope())
        {
            Assert.That(onTheSameDay!.Publication.Id, Is.EqualTo("paperbase:42v2"));
            Assert.That(onTheNextDay!.Publication.Id, Is.EqualTo("paperbase:42v3"));
            Assert.That(await File.ReadAllTextAsync(onTheNextDay.FilePath!), Is.EqualTo("The third version."));
        }
    }

    [Test]
    public async Task OnlyTheDatabaseKnowsWhetherAVersionReadByItsNumberIsTheLatestOne()
    {
        var provider = new FakePaperProvider(this.folder);
        await this.LoadAsync(provider, "paperbase:42v2");
        await this.LoadAsync(provider, "paperbase:42");

        using (Assert.EnterMultipleScope())
        {
            Assert.That(provider.PublicationRequests, Is.EqualTo(2));
            Assert.That(provider.FullTextRequests, Is.EqualTo(1));
        }
    }

    [Test]
    public async Task WhileTheDatabaseDoesNotAnswerTheLatestVersionWhichIsThereHasToDo()
    {
        var provider = new FakePaperProvider(this.folder);
        foreach (var version in new[] { "42v9", "42v10", "42v2", "421v11" })
        {
            provider.Paper = PaperOf(version);
            provider.Text = version;
            await this.LoadAsync(provider, $"paperbase:{version}");
        }

        foreach (var failure in Enum.GetValues<ScholarlyDatabaseFailure>())
        {
            provider.Failure = failure;
            var latest = await this.LoadAsync(provider, "paperbase:42");
            var second = await this.LoadAsync(provider, "paperbase:42v2");

            using (Assert.EnterMultipleScope())
            {
                Assert.That(latest!.Publication.Id, Is.EqualTo("paperbase:42v10"), "The ID of another paper only starts alike.");
                Assert.That(await File.ReadAllTextAsync(latest.FilePath!), Is.EqualTo("42v10"));
                Assert.That(latest.MayBeOutdated, Is.True, failure.ToString());
                Assert.That(second!.Publication.Id, Is.EqualTo("paperbase:42v2"));
                Assert.That(second.MayBeOutdated, Is.False, "The text of a version never changes.");
            }
        }
    }

    [TestCase("paperbase:42")]
    [TestCase("paperbase:42v3")]
    public async Task APaperWhichIsNotThereNeedsTheDatabase(string id)
    {
        var provider = new FakePaperProvider(this.folder) { Paper = PaperOf("421v1") };
        await this.LoadAsync(provider, "paperbase:421v1");
        provider.Failure = ScholarlyDatabaseFailure.UNREACHABLE;

        await Assert.ThrowsAsync<ScholarlyDatabaseException>(() => this.LoadAsync(provider, id));
    }

    [Test]
    public async Task WhileTheDatabaseDoesNotAnswerTheOtherFormHasToDo()
    {
        var provider = new FakePaperProvider(this.folder) { Text = "The web page.", DocumentText = "The PDF file." };
        await this.LoadAsync(provider, "paperbase:42v2");
        provider.Failure = ScholarlyDatabaseFailure.TIMED_OUT;
        var paper = await this.LoadAsync(provider, "https://paperbase.example.org/pdf/42v2");

        using (Assert.EnterMultipleScope())
        {
            Assert.That(await File.ReadAllTextAsync(paper!.FilePath!), Is.EqualTo("The web page."));
            Assert.That(paper.MayBeOutdated, Is.False);
        }
    }

    [Test]
    public async Task AVersionIsOnlyOutdatedWhenTheDatabaseNamedNoneOrANewerOne()
    {
        var provider = new FakePaperProvider(this.folder) { Text = "The web page.", DocumentText = "The PDF file." };
        await this.LoadAsync(provider, "paperbase:42v2");
        provider.FullTextFailure = ScholarlyDatabaseFailure.TIMED_OUT;
        var latest = await this.LoadAsync(provider, "https://paperbase.example.org/pdf/42");
        provider.Paper = PaperOf("42v3");
        var outdated = await this.LoadAsync(provider, "paperbase:42");

        using (Assert.EnterMultipleScope())
        {
            Assert.That(await File.ReadAllTextAsync(latest!.FilePath!), Is.EqualTo("The web page."));
            Assert.That(latest.MayBeOutdated, Is.False, "The database just named this version.");
            Assert.That(outdated!.Publication.Id, Is.EqualTo("paperbase:42v2"));
            Assert.That(outdated.MayBeOutdated, Is.True);
        }
    }

    [Test]
    public async Task WithoutDocumentsAPdfFileIsNoWayOut()
    {
        var provider = new FakePaperProvider(this.folder) { DocumentText = "The PDF file." };
        await this.LoadAsync(provider, "https://paperbase.example.org/pdf/42v2");
        provider.Failure = ScholarlyDatabaseFailure.UNREACHABLE;

        await Assert.ThrowsAsync<ScholarlyDatabaseException>(() => this.LoadAsync(provider, "paperbase:42v2", DOCUMENTS with { Access = DocumentAccess.OFF }));
    }

    [Test]
    public async Task TwoChatsWhichWantTheSamePaperShareTheLoad()
    {
        var mayLoad = new TaskCompletionSource();
        var provider = new FakePaperProvider(this.folder) { MayLoad = mayLoad.Task };
        var loads = Task.WhenAll(this.LoadAsync(provider, "paperbase:42v2"), this.LoadAsync(provider, "paperbase:42"));
        mayLoad.SetResult();
        var papers = await loads;

        using (Assert.EnterMultipleScope())
        {
            Assert.That(provider.FullTextRequests, Is.EqualTo(1));
            Assert.That(papers[1]!.FilePath, Is.EqualTo(papers[0]!.FilePath));
        }
    }

    [Test]
    public async Task APaperNobodyKnowsIsNotLoaded()
    {
        var provider = new FakePaperProvider(this.folder);
        var paper = await this.LoadAsync(provider, "paperbase:7");

        using (Assert.EnterMultipleScope())
        {
            Assert.That(paper, Is.Null);
            Assert.That(provider.FullTextRequests, Is.Zero);
        }
    }

    [Test]
    public async Task AMissingFullTextIsAskedForAgain()
    {
        var provider = new FakePaperProvider(this.folder) { MissingBecause = FullTextMissingReason.TOO_LARGE };
        var missing = await this.LoadAsync(provider, "paperbase:42v2");
        provider.MissingBecause = null;
        var found = await this.LoadAsync(provider, "paperbase:42v2");

        using (Assert.EnterMultipleScope())
        {
            Assert.That(missing!.FilePath, Is.Null);
            Assert.That(missing.MissingBecause, Is.EqualTo(FullTextMissingReason.TOO_LARGE));
            Assert.That(missing.Publication.Abstract, Is.EqualTo(FakePaperProvider.PAPER.Abstract));
            Assert.That(found!.FilePath, Is.Not.Null, "The user may have allowed larger documents meanwhile.");
        }
    }

    [TestCase(".pdf", FullTextMissingReason.DOCUMENTS_SWITCHED_OFF)]
    [TestCase(".md", null)]
    public async Task ADocumentLoadedBeforeStaysClosedOnceTheSettingsAllowNone(string fileExtension, FullTextMissingReason? expectedReason)
    {
        var provider = new FakePaperProvider(this.folder) { FileExtension = fileExtension };
        await this.LoadAsync(provider, "paperbase:42v2");
        var paper = await this.LoadAsync(provider, "paperbase:42v2", DOCUMENTS with { Access = DocumentAccess.OFF });

        using (Assert.EnterMultipleScope())
        {
            Assert.That(paper!.MissingBecause, Is.EqualTo(expectedReason));
            Assert.That(paper.FilePath is null, Is.EqualTo(expectedReason is not null));
            Assert.That(provider.FullTextRequests, Is.EqualTo(1));
        }
    }

    [Test]
    public async Task WhoeverNamesThePdfFileGetsIt()
    {
        var provider = new FakePaperProvider(this.folder) { Text = "The web page.", DocumentText = "The PDF file." };
        var page = await this.LoadAsync(provider, "paperbase:42v2");
        var document = await this.LoadAsync(provider, "https://paperbase.example.org/pdf/42v2");
        var documentAgain = await this.LoadAsync(provider, "https://paperbase.example.org/pdf/42");
        var pageAgain = await this.LoadAsync(provider, "https://paperbase.example.org/abs/42v2");

        using (Assert.EnterMultipleScope())
        {
            Assert.That(await File.ReadAllTextAsync(page!.FilePath!), Is.EqualTo("The web page."));
            Assert.That(await File.ReadAllTextAsync(document!.FilePath!), Is.EqualTo("The PDF file."));
            Assert.That(documentAgain!.FilePath, Is.EqualTo(document.FilePath));
            Assert.That(pageAgain!.FilePath, Is.EqualTo(page.FilePath));
            Assert.That(provider.FullTextRequests, Is.EqualTo(2), "Each form is loaded once.");
            Assert.That(provider.PublicationRequests, Is.EqualTo(2), "What the database says about a version stays true. It is asked only which one is the latest.");
        }
    }

    [Test]
    public async Task APaperWhichIsOnlyThereAsAPdfFileIsLoadedOnce()
    {
        var provider = new FakePaperProvider(this.folder) { FileExtension = ".pdf", DocumentText = "The PDF file." };
        var paper = await this.LoadAsync(provider, "paperbase:42v2");
        var document = await this.LoadAsync(provider, "https://paperbase.example.org/pdf/42v2");

        using (Assert.EnterMultipleScope())
        {
            Assert.That(document!.FilePath, Is.EqualTo(paper!.FilePath));
            Assert.That(provider.FullTextRequests, Is.EqualTo(1));
        }
    }

    [Test]
    public async Task TheWebVersionIsAskedForOnlyUntilThereTurnsOutToBeNone()
    {
        var provider = new FakePaperProvider(this.folder) { FileExtension = ".pdf", DocumentText = "The PDF file." };
        var document = await this.LoadAsync(provider, "https://paperbase.example.org/pdf/42v2");
        await this.LoadAsync(provider, "paperbase:42v2");
        var paper = await this.LoadAsync(provider, "paperbase:42v2");

        using (Assert.EnterMultipleScope())
        {
            Assert.That(paper!.FilePath, Is.EqualTo(document!.FilePath));
            Assert.That(provider.FullTextRequests, Is.EqualTo(2));
        }
    }

    [Test]
    public async Task WithoutDocumentsThePdfFileGivesWayToTheOtherForm()
    {
        var provider = new FakePaperProvider(this.folder) { Text = "The web page.", DocumentText = "The PDF file." };
        await this.LoadAsync(provider, "https://paperbase.example.org/pdf/42v2");
        var paper = await this.LoadAsync(provider, "https://paperbase.example.org/pdf/42v2", DOCUMENTS with { Access = DocumentAccess.OFF });

        using (Assert.EnterMultipleScope())
        {
            Assert.That(await File.ReadAllTextAsync(paper!.FilePath!), Is.EqualTo("The web page."));
            Assert.That(paper.MissingBecause, Is.Null);
        }
    }

    [Test]
    public async Task APdfFileNobodyCouldReadLeavesTheOtherFormForEverybody()
    {
        var provider = new FakePaperProvider(this.folder) { Text = "The web page.", DocumentText = null };
        var insteadOfTheDocument = await this.LoadAsync(provider, "https://paperbase.example.org/pdf/42v2");
        var paper = await this.LoadAsync(provider, "paperbase:42v2");

        using (Assert.EnterMultipleScope())
        {
            Assert.That(await File.ReadAllTextAsync(insteadOfTheDocument!.FilePath!), Is.EqualTo("The web page."));
            Assert.That(paper!.FilePath, Is.EqualTo(insteadOfTheDocument.FilePath));
            Assert.That(provider.FullTextRequests, Is.EqualTo(1));
        }
    }

    private static Publication PaperOf(string number) => FakePaperProvider.PAPER with { Id = $"paperbase:{number}", Address = $"https://paperbase.example.org/abs/{number}" };

    private Task<LoadedPaper?> LoadAsync(FakePaperProvider provider, string id, WebDocumentSettings? documents = null) => this.library.LoadAsync(provider.FindReference(id)!, documents ?? DOCUMENTS, _ => { }, CancellationToken.None);
}