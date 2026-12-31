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
    private static readonly WebDocumentSettings DOCUMENTS = new(DocumentAccess.UNRESTRICTED, 1024 * 1024);

    private string folder = null!;
    private PaperLibrary library = null!;

    [SetUp]
    public void CreateLibrary()
    {
        this.folder = Directory.CreateTempSubdirectory("paper-library-").FullName;
        var cache = new ScholarlyDocumentCache(NullLogger<ScholarlyDocumentCache>.Instance, new ManualClock(), () => ScholarlyDocumentCache.DirectoryIn(this.folder), 1024 * 1024);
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
    public async Task WithoutAVersionOnlyTheDatabaseKnowsTheLatestOne()
    {
        var provider = new FakePaperProvider(this.folder);
        var first = await this.LoadAsync(provider, "paperbase:42");
        await this.LoadAsync(provider, "paperbase:42");

        using (Assert.EnterMultipleScope())
        {
            Assert.That(first!.Publication.Id, Is.EqualTo("paperbase:42v2"), "The next call names the version, so that it reads the same text.");
            Assert.That(provider.PublicationRequests, Is.EqualTo(2));
            Assert.That(provider.FullTextRequests, Is.EqualTo(1));
        }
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

    private Task<LoadedPaper?> LoadAsync(FakePaperProvider provider, string id, WebDocumentSettings? documents = null) => this.library.LoadAsync(provider.FindReference(id)!, documents ?? DOCUMENTS, _ => { }, CancellationToken.None);
}