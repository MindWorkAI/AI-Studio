using AIStudio.Tests.Tools.Web;
using AIStudio.Tools;
using AIStudio.Tools.ToolCallingSystem.ToolCallingImplementations.ScientificLiterature;

using Microsoft.Extensions.Logging.Abstractions;

namespace AIStudio.Tests.Tools.ToolCalling.ScientificLiterature;

/// <summary>
/// Checks that the cache hands out the papers it took in as long as somebody uses them, and never something else.
/// </summary>
[TestFixture]
public sealed class ScholarlyDocumentCacheTests
{
    private const string DATABASE = "arxiv";

    private const string ID = "arxiv:hep-th/9711200v3";

    private const string LICENSE = "https://creativecommons.org/licenses/by/4.0/";

    private static readonly TimeSpan UNUSED = TimeSpan.FromDays(ScholarlyDocumentCache.UNUSED_DAYS);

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

        var added = await this.cache.AddAsync(DATABASE, publication, LICENSE, download, ".pdf", true, CancellationToken.None);
        var found = await this.cache.TryFindAsync(DATABASE, ID, CancellationToken.None);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(File.Exists(download), Is.False, "The file moved into the cache.");
            Assert.That(found, Is.Not.Null);
            Assert.That(found!.DocumentPath, Is.EqualTo(added.DocumentPath));
            Assert.That(Path.GetExtension(found.DocumentPath), Is.EqualTo(".pdf"), "The extension tells the runtime what to read.");
            Assert.That(await File.ReadAllTextAsync(found.DocumentPath!), Is.EqualTo("The full text: ä ß € é ø ş ł ж 日本 한."));
            Assert.That(found.WebVersionPath, Is.Null);
            Assert.That(found.HasNoWebVersion, Is.True);
            Assert.That(found.License, Is.EqualTo(LICENSE));
            Assert.That(found.Publication with { Authors = [] }, Is.EqualTo(publication with { Authors = [] }));
            Assert.That(found.Publication.Authors, Is.EqualTo(publication.Authors));
        }
    }

    [Test]
    public async Task AnotherVersionIsAnotherPaper()
    {
        await this.AddAsync(ID);

        Assert.That(await this.cache.TryFindAsync(DATABASE, "arxiv:hep-th/9711200v2", CancellationToken.None), Is.Null);
    }

    [TestCase("arxiv", ID, "arxiv/hep-th_9711200v3")]
    [TestCase("arxiv", "arxiv:2305.06983v2", "arxiv/2305.06983v2")]
    [TestCase("paperbase", "paperbase:10.1000/x:y<z>|ä..\\..v1", "paperbase/10.1000_x_y_z___.._..v1", Description = "No sign leads to another folder, nor to a name which a file system refuses.")]
    public async Task WhoeverLooksIntoTheFolderFindsThePaper(string databaseKey, string id, string expectedPath)
    {
        await this.cache.AddAsync(databaseKey, PaperOf(id), null, await this.DownloadAsync("The web page."), ".md", false, CancellationToken.None);
        await this.cache.AddAsync(databaseKey, PaperOf(id), null, await this.DownloadAsync("The PDF file."), ".pdf", false, CancellationToken.None);

        var names = Directory.GetFiles(this.CacheFolder, "*", SearchOption.AllDirectories).Select(path => Path.GetRelativePath(this.CacheFolder, path).Replace('\\', '/'));
        Assert.That(names, Is.EquivalentTo(new[] { $"{expectedPath}.json", $"{expectedPath}.md", $"{expectedPath}.pdf" }));
    }

    [Test]
    public async Task TwoIdsWithTheSameNameAreNotMixedUp()
    {
        await this.AddAsync("arxiv:hep-th/9711200v3");

        Assert.That(await this.cache.TryFindAsync(DATABASE, "arxiv:hep-th_9711200v3", CancellationToken.None), Is.Null);
    }

    [Test]
    public async Task TheVersionsOfAPaperAreFoundByWhatTheirIdsShare()
    {
        await this.AddAsync("arxiv:hep-th/9711200v3");
        var paper = await this.AddAsync("arxiv:hep-th/9711200v1");
        await this.AddAsync("arxiv:2305.06983v2");
        File.Copy(Path.ChangeExtension(paper.DocumentPath!, ".json"), Path.ChangeExtension(paper.DocumentPath!, " copy.json"));

        var papers = await this.cache.FindAllAsync(DATABASE, "arxiv:hep-th/9711200", CancellationToken.None);
        using (Assert.EnterMultipleScope())
        {
            Assert.That(papers.Select(found => found.Publication.Id), Is.EquivalentTo(new[] { "arxiv:hep-th/9711200v3", "arxiv:hep-th/9711200v1" }));
            Assert.That(await this.cache.FindAllAsync("paperbase", "paperbase:1", CancellationToken.None), Is.Empty);
        }
    }

    [Test]
    public async Task AnotherFormKeepsWhichVersionIsTheLatest()
    {
        await this.AddAsync(ID);
        await this.cache.NoteLatestVersionAsync(DATABASE, ID, CancellationToken.None);
        await this.cache.NoteLatestVersionAsync(DATABASE, "arxiv:2305.06983v2", CancellationToken.None);
        var paper = await this.AddAsync(ID, "The web page.", ".md");

        using (Assert.EnterMultipleScope())
        {
            Assert.That(this.cache.IsLatestVersion(paper), Is.True);
            Assert.That(this.cache.IsLatestVersion((await this.cache.TryFindAsync(DATABASE, ID, CancellationToken.None))!), Is.True);
            Assert.That(this.cache.IsLatestVersion(paper with { LatestAsOf = null }), Is.False);
            Assert.That(this.cache.IsLatestVersion(paper with { LatestAsOf = this.clock.GetUtcNow() + TimeSpan.FromDays(300) }), Is.False, "Somebody set the clock of the computer back.");
            Assert.That(await this.cache.TryFindAsync(DATABASE, "arxiv:2305.06983v2", CancellationToken.None), Is.Null, "Nothing is noted about a paper which is not there.");
        }
    }

    [Test]
    public async Task APdfFileLiesNextToTheWebVersion()
    {
        await this.AddAsync(ID, "The web page.", ".md");
        var before = await this.cache.TryFindAsync(DATABASE, ID, CancellationToken.None);
        await this.cache.AddAsync(DATABASE, PaperOf(ID), null, await this.DownloadAsync("The PDF file."), ".pdf", false, CancellationToken.None);
        var paper = await this.cache.TryFindAsync(DATABASE, ID, CancellationToken.None);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(before!.FindFile(wantsDocument: true), Is.Null);
            Assert.That(await File.ReadAllTextAsync(paper!.FindFile(wantsDocument: false)!), Is.EqualTo("The web page."));
            Assert.That(await File.ReadAllTextAsync(paper.FindFile(wantsDocument: true)!), Is.EqualTo("The PDF file."));
            Assert.That(paper.License, Is.EqualTo(LICENSE), "The PDF file does not say, but the web page did.");
        }
    }

    [TestCase(false, false)]
    [TestCase(true, true, Description = "Nobody has to ask for the web version again.")]
    public async Task APdfFileServesEverybodyOnceThereIsNoWebVersion(bool hasNoWebVersion, bool expectedToServe)
    {
        await this.cache.AddAsync(DATABASE, PaperOf(ID), null, await this.DownloadAsync("The PDF file."), ".pdf", false, CancellationToken.None);
        await this.cache.AddAsync(DATABASE, PaperOf(ID), null, await this.DownloadAsync("The PDF file."), ".pdf", hasNoWebVersion, CancellationToken.None);
        var paper = await this.cache.TryFindAsync(DATABASE, ID, CancellationToken.None);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(paper!.FindFile(wantsDocument: true), Is.Not.Null);
            Assert.That(paper.FindFile(wantsDocument: false) is not null, Is.EqualTo(expectedToServe));
        }
    }

    [Test]
    public async Task APaperStaysAsLongAsSomebodyReadsIt()
    {
        var paper = await this.AddAsync(ID);
        await this.AddAsync("arxiv:2305.00001v1");
        this.clock.Advance(UNUSED - TimeSpan.FromHours(1));
        this.cache.MarkAsUsed(paper.DocumentPath!);
        this.clock.Advance(TimeSpan.FromHours(2));

        var removed = this.RemoveUnused();

        using (Assert.EnterMultipleScope())
        {
            Assert.That(removed, Is.EqualTo(2), "The full text and what is known about it.");
            Assert.That((await this.cache.TryFindAsync(DATABASE, ID, CancellationToken.None))!.DocumentPath, Is.Not.Null);
            Assert.That(await this.cache.TryFindAsync(DATABASE, "arxiv:2305.00001v1", CancellationToken.None), Is.Null);
        }
    }

    [Test]
    public async Task AFormWhichNobodyReadsGoesAlone()
    {
        await this.AddAsync(ID);
        var paper = await this.AddAsync(ID, "The web page.", ".md");
        this.clock.Advance(UNUSED + TimeSpan.FromHours(1));
        this.cache.MarkAsUsed(paper.WebVersionPath!);

        this.RemoveUnused();
        var found = await this.cache.TryFindAsync(DATABASE, ID, CancellationToken.None);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(found!.WebVersionPath, Is.Not.Null);
            Assert.That(found.DocumentPath, Is.Null);
        }
    }

    [Test]
    public async Task WhatLiesNextToTheFoldersOfTheDatabasesGoesAsWell()
    {
        await this.AddAsync(ID);
        var stray = Path.Combine(this.CacheFolder, "stray.pdf");
        await File.WriteAllTextAsync(stray, "Nobody knows whose file this is.");
        File.SetLastWriteTimeUtc(stray, this.clock.GetUtcNow().UtcDateTime);
        this.clock.Advance(UNUSED + TimeSpan.FromHours(1));

        this.RemoveUnused();

        Assert.That(Directory.GetFiles(this.CacheFolder, "*", SearchOption.AllDirectories), Is.Empty);
    }

    [Test]
    public void WithoutAFolderNothingGoes() => Assert.That(this.RemoveUnused(), Is.Zero);

    [Test]
    public async Task WhoeverLoadsAPaperSecondGetsTheFileOfTheFirst()
    {
        await this.AddAsync(ID, "The first copy.");
        var second = await this.DownloadAsync("The second copy.");

        var added = await this.cache.AddAsync(DATABASE, PaperOf(ID), null, second, ".pdf", false, CancellationToken.None);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(await File.ReadAllTextAsync(added.DocumentPath!), Is.EqualTo("The first copy."), "Somebody may be reading the file.");
            Assert.That(added.License, Is.EqualTo(LICENSE));
            Assert.That(File.Exists(second), Is.False);
        }
    }

    [Test]
    public async Task ThePapersUnusedForTheLongestTimeMakeRoomInAllDatabases()
    {
        this.cache = this.CacheOf(30_000);
        var first = await this.cache.AddAsync("paperbase", PaperOf("paperbase:1"), null, await this.DownloadAsync(new string('x', 9_000)), ".md", false, CancellationToken.None);
        foreach (var number in Enumerable.Range(2, 2))
        {
            this.clock.Advance(TimeSpan.FromMinutes(1));
            await this.AddAsync($"arxiv:2305.0000{number}v1", new string('x', 9_000));
        }

        this.clock.Advance(TimeSpan.FromMinutes(1));
        this.cache.MarkAsUsed(first.WebVersionPath!);
        this.clock.Advance(TimeSpan.FromMinutes(1));
        await this.AddAsync("arxiv:2305.00004v1", new string('x', 9_000));

        using (Assert.EnterMultipleScope())
        {
            Assert.That(await this.cache.TryFindAsync("paperbase", "paperbase:1", CancellationToken.None), Is.Not.Null, "It came first, but somebody read it since.");
            Assert.That(await this.cache.TryFindAsync(DATABASE, "arxiv:2305.00002v1", CancellationToken.None), Is.Null, "Four papers do not fit.");
            Assert.That(await this.cache.TryFindAsync(DATABASE, "arxiv:2305.00003v1", CancellationToken.None), Is.Not.Null);
            Assert.That(await this.cache.TryFindAsync(DATABASE, "arxiv:2305.00004v1", CancellationToken.None), Is.Not.Null);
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
            Assert.That(File.Exists(large.DocumentPath), Is.True);
            Assert.That(await this.cache.TryFindAsync(DATABASE, "arxiv:2305.00001v1", CancellationToken.None), Is.Null);
        }
    }

    [Test]
    public async Task WhatACrashLeftBehindIsNoPaperAndMakesRoom()
    {
        this.cache = this.CacheOf(5_000);
        var paper = await this.AddAsync(ID, new string('x', 3_000));
        File.Delete(Path.ChangeExtension(paper.DocumentPath!, ".json"));

        var found = await this.cache.TryFindAsync(DATABASE, ID, CancellationToken.None);
        this.clock.Advance(TimeSpan.FromMinutes(1));
        await this.AddAsync("arxiv:2305.00001v1", new string('x', 3_000));

        using (Assert.EnterMultipleScope())
        {
            Assert.That(found, Is.Null, "Without the JSON file, nobody knows what the full text belongs to.");
            Assert.That(File.Exists(paper.DocumentPath), Is.False);
        }
    }

    [Test]
    public async Task APaperWhoseTextIsGoneIsLoadedAgain()
    {
        var paper = await this.AddAsync(ID);
        File.Delete(paper.DocumentPath!);
        var before = await this.cache.TryFindAsync(DATABASE, ID, CancellationToken.None);
        var after = await this.AddAsync(ID, "The new copy.");

        using (Assert.EnterMultipleScope())
        {
            Assert.That(before!.FindFile(wantsDocument: true), Is.Null);
            Assert.That(await File.ReadAllTextAsync(after.DocumentPath!), Is.EqualTo("The new copy."));
        }
    }

    [TestCase("no JSON at all")]
    [TestCase("null")]
    [TestCase("{}")]
    [TestCase("""{"publication":null}""")]
    [TestCase("""{"publication":{"id":"arxiv:hep-th/9711200v3","title":"T","address":"https://arxiv.org/abs/hep-th/9711200v3","abstract":"A","authors":null}}""")]
    [TestCase("""{"publication":{"id":"arxiv:hep-th/9711200v3","title":"T","address":"https://arxiv.org/abs/hep-th/9711200v3","abstract":"A","authors":[null]}}""")]
    [TestCase("""{"publication":{"id":"arxiv:2305.06983v2","title":"T","address":"https://arxiv.org/abs/2305.06983v2","abstract":"A","authors":[]}}""")]
    public async Task ADescriptionSomebodyChangedByHandIsNoPaper(string description)
    {
        var paper = await this.AddAsync(ID);
        await File.WriteAllTextAsync(Path.ChangeExtension(paper.DocumentPath!, ".json"), description);

        Assert.That(await this.cache.TryFindAsync(DATABASE, ID, CancellationToken.None), Is.Null);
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

        await Assert.ThrowsAsync<ArgumentException>(() => this.cache.AddAsync(DATABASE, PaperOf(ID), null, download, extension, false, CancellationToken.None));

        Assert.That(File.Exists(download), Is.True);
    }

    private static Publication PaperOf(string id) => new()
    {
        Id = id,
        Address = $"https://papers.example.org/{Uri.EscapeDataString(id)}",
        Title = "The Large N Limit of Superconformal Field Theories and Supergravity",
        Authors = ["Juan Maldacena", "Jürgen Müller", "山田 太郎"],
        Year = 1997,
        Venue = "Adv.Theor.Math.Phys.2:231-252,1998",
        Doi = "10.1023/A:1026654312961",
        ArxivId = "hep-th/9711200",
        Version = "3",
        Type = BibliographicReferenceType.PREPRINT,
        IsPreprint = true,
        Abstract = "We show that the large $N$ limit of certain conformal field theories …",
    };

    private ScholarlyDocumentCache CacheOf(long maxBytes) => new(NullLogger<ScholarlyDocumentCache>.Instance, this.clock, () => this.CacheFolder, maxBytes);

    private async Task<CachedPaper> AddAsync(string id, string text = "The full text.", string extension = ".pdf") =>
        await this.cache.AddAsync(DATABASE, PaperOf(id), LICENSE, await this.DownloadAsync(text), extension, false, CancellationToken.None);

    private int RemoveUnused() => ScholarlyDocumentCache.RemoveUnused(this.CacheFolder, this.clock.GetUtcNow(), NullLogger.Instance, CancellationToken.None);

    private async Task<string> DownloadAsync(string text)
    {
        var path = Path.Combine(this.folder, $"{Guid.NewGuid():N}");
        await File.WriteAllTextAsync(path, text);
        return path;
    }
}