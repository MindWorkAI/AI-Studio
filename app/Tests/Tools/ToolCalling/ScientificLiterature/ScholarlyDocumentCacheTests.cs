using AIStudio.Tests.Tools.Web;
using AIStudio.Tools;
using AIStudio.Tools.ToolCallingSystem.ToolCallingImplementations.ScientificLiterature;

using Microsoft.Extensions.Logging.Abstractions;

namespace AIStudio.Tests.Tools.ToolCalling.ScientificLiterature;

/// <summary>
/// Checks that the cache hands out the papers it took in for a while, and never more or something else.
/// </summary>
[TestFixture]
public sealed class ScholarlyDocumentCacheTests
{
    private const string ID = "arxiv:hep-th/9711200v3";

    private const string LICENSE = "https://creativecommons.org/licenses/by/4.0/";

    private static readonly TimeSpan KEPT_FOR = TimeSpan.FromDays(ScholarlyDocumentCache.KEPT_DAYS);

    private string folder = null!;
    private ManualClock clock = null!;
    private ScholarlyDocumentCache cache = null!;

    private string CacheFolder => ScholarlyDocumentCache.DirectoryIn(this.folder);

    [SetUp]
    public void CreateCache()
    {
        this.folder = Directory.CreateTempSubdirectory("scholarly-cache-").FullName;
        this.clock = new();
        this.cache = this.CacheOf(1024 * 1024);
    }

    [TearDown]
    public void DeleteFolder() => Directory.Delete(this.folder, true);

    [Test]
    public async Task APaperComesBackWithEverythingKnownAboutIt()
    {
        var publication = PaperOf(ID);
        var download = await this.DownloadAsync("The full text: ä ß € é ø ş ł ж 日本 한.");

        var added = await this.cache.AddAsync(publication, false, LICENSE, download, ".pdf", CancellationToken.None);
        var found = await this.cache.TryFindAsync(ID, false, CancellationToken.None);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(File.Exists(download), Is.False, "The file moved into the cache.");
            Assert.That(found, Is.Not.Null);
            Assert.That(found!.FilePath, Is.EqualTo(added.FilePath));
            Assert.That(Path.GetExtension(found.FilePath), Is.EqualTo(".pdf"), "The extension tells the runtime what to read.");
            Assert.That(await File.ReadAllTextAsync(found.FilePath), Is.EqualTo("The full text: ä ß € é ø ş ł ж 日本 한."));
            Assert.That(found.License, Is.EqualTo(LICENSE));
            Assert.That(found.Publication with { Authors = [] }, Is.EqualTo(publication with { Authors = [] }));
            Assert.That(found.Publication.Authors, Is.EqualTo(publication.Authors));
        }
    }

    [Test]
    public async Task AnotherVersionIsAnotherPaper()
    {
        await this.AddAsync(ID);

        Assert.That(await this.cache.TryFindAsync("arxiv:hep-th/9711200v2", false, CancellationToken.None), Is.Null);
    }

    [Test]
    public async Task ADocumentWhichSomebodyWantedLiesNextToTheOtherForm()
    {
        await this.AddAsync(ID, "The web page.", ".md");
        var before = await this.cache.TryFindAsync(ID, true, CancellationToken.None);
        await this.cache.AddAsync(PaperOf(ID), true, null, await this.DownloadAsync("The PDF file."), ".pdf", CancellationToken.None);
        var page = await this.cache.TryFindAsync(ID, false, CancellationToken.None);
        var document = await this.cache.TryFindAsync(ID, true, CancellationToken.None);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(before, Is.Null);
            Assert.That(await File.ReadAllTextAsync(page!.FilePath), Is.EqualTo("The web page."));
            Assert.That(await File.ReadAllTextAsync(document!.FilePath), Is.EqualTo("The PDF file."));
        }
    }

    [Test]
    public async Task APaperGoesSomeDaysAfterItWasLoadedAlthoughSomebodyReadsIt()
    {
        await this.AddAsync(ID);

        this.clock.Advance(KEPT_FOR - TimeSpan.FromHours(1));
        var shortlyBefore = await this.cache.TryFindAsync(ID, false, CancellationToken.None);
        this.clock.Advance(TimeSpan.FromHours(2));
        var shortlyAfter = await this.cache.TryFindAsync(ID, false, CancellationToken.None);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(shortlyBefore, Is.Not.Null);
            Assert.That(shortlyAfter, Is.Null);
        }
    }

    [Test]
    public async Task APaperWhoseTimeIsOverComesInAgain()
    {
        await this.AddAsync(ID, "The old copy.");
        this.clock.Advance(KEPT_FOR + TimeSpan.FromDays(1));

        await this.AddAsync(ID, "The new copy.", ".md");
        var found = await this.cache.TryFindAsync(ID, false, CancellationToken.None);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(await File.ReadAllTextAsync(found!.FilePath), Is.EqualTo("The new copy."));
            Assert.That(Directory.GetFiles(this.CacheFolder), Has.Length.EqualTo(2), "The old copy in another format is gone.");
        }
    }

    [Test]
    public async Task WhoeverLoadsAPaperSecondGetsTheFileOfTheFirst()
    {
        await this.AddAsync(ID, "The first copy.");
        var second = await this.DownloadAsync("The second copy.");

        var added = await this.cache.AddAsync(PaperOf(ID), false, null, second, ".pdf", CancellationToken.None);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(await File.ReadAllTextAsync(added.FilePath), Is.EqualTo("The first copy."), "Somebody may be reading the file.");
            Assert.That(added.License, Is.EqualTo(LICENSE));
            Assert.That(File.Exists(second), Is.False);
        }
    }

    [Test]
    public async Task ThePapersLoadedFirstMakeRoom()
    {
        this.cache = this.CacheOf(30_000);
        foreach (var number in Enumerable.Range(1, 4))
        {
            await this.AddAsync($"arxiv:2305.0000{number}v1", new string('x', 9_000));
            this.clock.Advance(TimeSpan.FromMinutes(1));
        }

        using (Assert.EnterMultipleScope())
        {
            Assert.That(await this.cache.TryFindAsync("arxiv:2305.00001v1", false, CancellationToken.None), Is.Null, "It came first, and four papers do not fit.");
            foreach (var number in Enumerable.Range(2, 3))
                Assert.That(await this.cache.TryFindAsync($"arxiv:2305.0000{number}v1", false, CancellationToken.None), Is.Not.Null);
        }
    }

    [Test]
    public async Task ALargePaperStaysForTheCallWhichLoadedIt()
    {
        this.cache = this.CacheOf(1_000);
        await this.AddAsync("arxiv:2305.00001v1");

        var large = await this.AddAsync(ID, new string('x', 5_000));

        using (Assert.EnterMultipleScope())
        {
            Assert.That(File.Exists(large.FilePath), Is.True);
            Assert.That(await this.cache.TryFindAsync("arxiv:2305.00001v1", false, CancellationToken.None), Is.Null);
        }
    }

    [Test]
    public async Task WhatACrashLeftBehindIsNoPaperAndMakesRoom()
    {
        this.cache = this.CacheOf(5_000);
        var paper = await this.AddAsync(ID, new string('x', 3_000));
        File.Delete(Path.ChangeExtension(paper.FilePath, ".json"));

        var found = await this.cache.TryFindAsync(ID, false, CancellationToken.None);
        this.clock.Advance(TimeSpan.FromMinutes(1));
        await this.AddAsync("arxiv:2305.00001v1", new string('x', 3_000));

        using (Assert.EnterMultipleScope())
        {
            Assert.That(found, Is.Null, "Without the JSON file, nobody knows whether the full text is complete.");
            Assert.That(File.Exists(paper.FilePath), Is.False);
        }
    }

    [Test]
    public async Task APaperWhoseTextIsGoneIsLoadedAgain()
    {
        var paper = await this.AddAsync(ID);
        File.Delete(paper.FilePath);

        Assert.That(await this.cache.TryFindAsync(ID, false, CancellationToken.None), Is.Null);
    }

    [TestCase("no JSON at all")]
    [TestCase("null")]
    [TestCase("{}")]
    [TestCase("""{"publication":null,"fileExtension":".pdf"}""")]
    [TestCase("""{"publication":{"id":"arxiv:hep-th/9711200v3","title":"T","address":"https://arxiv.org/abs/hep-th/9711200v3","abstract":"A","authors":null},"fileExtension":".pdf"}""")]
    [TestCase("""{"publication":{"id":"arxiv:hep-th/9711200v3","title":"T","address":"https://arxiv.org/abs/hep-th/9711200v3","abstract":"A","authors":[null]},"fileExtension":".pdf"}""")]
    [TestCase("""{"publication":{"id":"arxiv:2305.06983v2","title":"T","address":"https://arxiv.org/abs/2305.06983v2","abstract":"A","authors":[]},"fileExtension":".pdf"}""")]
    [TestCase("""{"publication":{"id":"arxiv:hep-th/9711200v3","title":"T","address":"https://arxiv.org/abs/hep-th/9711200v3","abstract":"A","authors":[]},"fileExtension":"/../../settings.pdf"}""")]
    [TestCase("""{"publication":{"id":"arxiv:hep-th/9711200v3","title":"T","address":"https://arxiv.org/abs/hep-th/9711200v3","abstract":"A","authors":[]},"fileExtension":".json"}""")]
    [TestCase("""{"publication":{"id":"arxiv:hep-th/9711200v3","title":"T","address":"https://arxiv.org/abs/hep-th/9711200v3","abstract":"A","authors":[]}}""")]
    public async Task ADescriptionSomebodyChangedByHandIsNoPaper(string description)
    {
        var paper = await this.AddAsync(ID);
        var descriptionPath = Path.ChangeExtension(paper.FilePath, ".json");
        await File.WriteAllTextAsync(descriptionPath, description);
        File.SetLastWriteTimeUtc(descriptionPath, this.clock.GetUtcNow().UtcDateTime);

        Assert.That(await this.cache.TryFindAsync(ID, false, CancellationToken.None), Is.Null);
    }

    [TestCase("pdf")]
    [TestCase(".")]
    [TestCase(".json")]
    [TestCase(".JSON")]
    [TestCase("./x")]
    [TestCase(".pdf/../x")]
    public async Task AnExtensionLeadsToNoOtherFile(string extension)
    {
        var download = await this.DownloadAsync("The full text.");

        await Assert.ThrowsAsync<ArgumentException>(() => this.cache.AddAsync(PaperOf(ID), false, null, download, extension, CancellationToken.None));

        Assert.That(File.Exists(download), Is.True);
    }

    [Test]
    public async Task ThePapersGoWithTheCleanupOfTheApp()
    {
        await this.AddAsync(ID);

        var removed = UnusedFiles.Remove(this.CacheFolder, KEPT_FOR, this.clock.GetUtcNow() + KEPT_FOR + TimeSpan.FromHours(1), NullLogger.Instance, CancellationToken.None);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(removed, Is.EqualTo(2), "The full text and what is known about it.");
            Assert.That(Directory.GetFiles(this.CacheFolder), Is.Empty);
        }
    }

    private static Publication PaperOf(string id) => new()
    {
        Id = id,
        Address = $"https://arxiv.org/abs/{id["arxiv:".Length..]}",
        Title = "The Large N Limit of Superconformal Field Theories and Supergravity",
        Authors = ["Juan Maldacena", "Jürgen Müller", "山田 太郎"],
        Year = 1997,
        Venue = "Adv.Theor.Math.Phys.2:231-252,1998",
        Doi = "10.1023/A:1026654312961",
        IsPreprint = true,
        Abstract = "We show that the large $N$ limit of certain conformal field theories …",
    };

    private ScholarlyDocumentCache CacheOf(long maxBytes) => new(NullLogger<ScholarlyDocumentCache>.Instance, this.clock, () => this.CacheFolder, maxBytes);

    private async Task<CachedPaper> AddAsync(string id, string text = "The full text.", string extension = ".pdf") =>
        await this.cache.AddAsync(PaperOf(id), false, LICENSE, await this.DownloadAsync(text), extension, CancellationToken.None);

    private async Task<string> DownloadAsync(string text)
    {
        var path = Path.Combine(this.folder, $"{Guid.NewGuid():N}");
        await File.WriteAllTextAsync(path, text);
        return path;
    }
}