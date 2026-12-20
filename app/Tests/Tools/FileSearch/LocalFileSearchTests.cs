using AIStudio.Tools;
using AIStudio.Tools.FileSearch;

namespace AIStudio.Tests.Tools.FileSearch;

/// <summary>
/// Checks what the file search finds, in which order, and page by page, without reading a file.
/// </summary>
[TestFixture]
public sealed class LocalFileSearchTests
{
    private static readonly DateTime SOME_DAY = new(2025, 3, 14, 9, 26, 53, DateTimeKind.Utc);

    private string testRoot = string.Empty;
    private FileSearchRoot home = null!;

    [SetUp]
    public void CreateTestRoot()
    {
        this.testRoot = Path.Combine(Path.GetTempPath(), $"ai-studio-file-search-{Guid.NewGuid():N}");
        this.home = new FileSearchRoot(FileSearchRoots.HOME_FOLDER_LABEL, Directory.CreateDirectory(Path.Combine(this.testRoot, "home")).FullName, true, FileSearchRootKind.FIXED);
    }

    [TearDown]
    public void DeleteTestRoot()
    {
        if (Directory.Exists(this.testRoot))
            Directory.Delete(this.testRoot, true);
    }

    [Test]
    public async Task FilesAreFoundByTheirNamesWithPathsWhichBeginWithTheLabel()
    {
        var invoice = await this.WriteFileAsync(["Dokumente", "Rechnungen", "2025-03 Rechnung.pdf"], SOME_DAY, 1234);
        await this.WriteFileAsync(["Dokumente", "notes.md"]);
        await this.WriteFileAsync(["Bild.PNG"], SOME_DAY.AddDays(1), 10);

        var result = await LocalFileSearch.SearchAsync(Request([this.HomeStart()], "*.pdf;*.png"), CancellationToken.None);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(result.Hits.Select(hit => hit.DisplayPath), Is.EqualTo(new[] { "~/Bild.PNG", "~/Dokumente/Rechnungen/2025-03 Rechnung.pdf" }), "The files of a folder come before its subfolders.");
            Assert.That(result.Hits.Select(hit => hit.DisplayPath), Has.None.Contains(this.testRoot), "The model never sees where the home folder lies, nor the name of the user.");
            Assert.That(result.Hits[1].FullPath, Is.EqualTo(invoice));
            Assert.That(result.Hits[1].SizeBytes, Is.EqualTo(1234));
            Assert.That(result.Hits[1].LastModifiedUtc, Is.EqualTo(SOME_DAY));
            Assert.That(result.Page, Is.EqualTo(1));
            Assert.That(result.HasMore, Is.False);
            Assert.That(result.InaccessibleFolderCount, Is.Zero);
            Assert.That(result.TimeBudgetExpired, Is.False);
        }
    }

    [Test]
    public async Task ExcludedFilesAndFoldersNeverComeBackEvenWhenAPatternNamesThem()
    {
        await this.WriteFileAsync(["Finanzen", "Steuer.pdf"]);
        await this.WriteFileAsync(["Projekte", "Finanzplan.pdf"]);
        await this.WriteFileAsync(["Projekte", "finanzen-2025.pdf"]);
        await this.WriteFileAsync(["Projekte", "Ma\u0308rz-Finanzen.pdf"]);

        var result = Search(Request([this.HomeStart()], "*finanzen*;*.pdf", "*finanzen*/;*finanzen*"));

        Assert.That(result.Hits.Select(hit => hit.DisplayPath), Is.EqualTo(new[] { "~/Projekte/Finanzplan.pdf" }));
    }

    [Test]
    public async Task HiddenFilesAndFoldersStayOutAlsoForAPatternWhichBeginsWithADot()
    {
        await this.WriteFileAsync([".env"]);
        await this.WriteFileAsync([".ssh", "id_ed25519.pub"]);
        await this.WriteFileAsync(["visible.txt"]);

        var result = Search(Request([this.HomeStart()], ".env;*;.*"));

        Assert.That(result.Hits.Select(hit => hit.DisplayPath), Is.EqualTo(new[] { "~/visible.txt" }));
    }

    [TestCase(":text:")]
    [TestCase(":documents:")]
    public void SelectorsAreRefusedSinceTheyReadFiles(string pattern)
    {
        var request = Request([this.HomeStart()], pattern);

        Assert.That(() => Search(request), Throws.ArgumentException);
    }

    [TestCase(0)]
    [TestCase(LocalFileSearch.MAX_PAGE + 1)]
    public void APageOutsideOfTheRangeIsRefused(int page)
    {
        var request = Request([this.HomeStart()], "*") with { Page = page };

        Assert.That(() => Search(request), Throws.TypeOf<ArgumentOutOfRangeException>());
    }

    [Test]
    public async Task NamesOfSeveralScriptsAreFoundWhateverTheirUnicodeNormalization()
    {
        await this.WriteFileAsync(["Rechnung Ma\u0308rz.pdf"]);
        await this.WriteFileAsync(["Ärger ß € é ø ş ł ж 日本 한.txt"]);

        var result = Search(Request([this.HomeStart()], "*März*;*日本*"));

        Assert.That(result.Hits.Select(hit => hit.DisplayPath), Is.EquivalentTo(new[] { "~/Rechnung Ma\u0308rz.pdf", "~/Ärger ß € é ø ş ł ж 日本 한.txt" }), "The path keeps the name as the file system returns it.");
    }

    [Test]
    public async Task TheDateFilterCountsItsFirstMomentButNotItsLast()
    {
        var firstMoment = new DateTime(2025, 3, 1, 0, 0, 0, DateTimeKind.Utc);
        var end = new DateTime(2025, 4, 1, 0, 0, 0, DateTimeKind.Utc);
        await this.WriteFileAsync(["before.txt"], firstMoment.AddTicks(-1));
        await this.WriteFileAsync(["first.txt"], firstMoment);
        await this.WriteFileAsync(["middle.txt"], SOME_DAY);
        await this.WriteFileAsync(["end.txt"], end);

        var result = Search(Request([this.HomeStart()], "*.txt") with { ModifiedFromUtc = firstMoment, ModifiedUntilUtc = end });

        Assert.That(result.Hits.Select(hit => hit.DisplayPath), Is.EqualTo(new[] { "~/first.txt", "~/middle.txt" }));
    }

    [Test]
    public async Task PagesInTheOrderOfTheFoldersFollowEachOtherWithoutGapsOrRepeats()
    {
        var expectedPaths = new List<string>();
        for (var number = 0; number < 60; number++)
        {
            await this.WriteFileAsync([$"file-{number:000}.txt"]);
            expectedPaths.Add($"~/file-{number:000}.txt");
        }

        for (var number = 0; number < 60; number++)
        {
            await this.WriteFileAsync(["sub", $"file-{number:000}.txt"]);
            expectedPaths.Add($"~/sub/file-{number:000}.txt");
        }

        var pages = Enumerable.Range(1, 3).Select(page => Search(Request([this.HomeStart()], "*.txt") with { Page = page })).ToList();

        using (Assert.EnterMultipleScope())
        {
            Assert.That(pages.Select(page => page.Hits.Count), Is.EqualTo(new[] { 50, 50, 20 }));
            Assert.That(pages.Select(page => page.HasMore), Is.EqualTo(new[] { true, true, false }));
            Assert.That(pages.SelectMany(page => page.Hits).Select(hit => hit.DisplayPath), Is.EqualTo(expectedPaths));
        }
    }

    [Test]
    public async Task TheNewestFilesOfAllFoldersComeFirstPageByPage()
    {
        var expectedPaths = new List<string>();
        for (var number = 0; number < 120; number++)
        {
            //
            // Spread over several folders, so that the order of the folders differs from the order
            // of the times:
            //
            var folder = $"folder-{number % 7}";
            await this.WriteFileAsync([folder, $"file-{number:000}.txt"], SOME_DAY.AddMinutes(number));
            expectedPaths.Insert(0, $"~/{folder}/file-{number:000}.txt");
        }

        var pages = Enumerable.Range(1, 3).Select(page => Search(Request([this.HomeStart()], "*.txt") with { Order = FileSearchOrder.NEWEST_FIRST, Page = page })).ToList();

        using (Assert.EnterMultipleScope())
        {
            Assert.That(pages.Select(page => page.Hits.Count), Is.EqualTo(new[] { 50, 50, 20 }));
            Assert.That(pages.Select(page => page.HasMore), Is.EqualTo(new[] { true, true, false }));
            Assert.That(pages.SelectMany(page => page.Hits).Select(hit => hit.DisplayPath), Is.EqualTo(expectedPaths));
        }
    }

    [Test]
    public async Task FilesChangedAtTheSameTimeFollowTheirPaths()
    {
        await this.WriteFileAsync(["b.txt"], SOME_DAY);
        await this.WriteFileAsync(["a", "z.txt"], SOME_DAY);
        await this.WriteFileAsync(["c.txt"], SOME_DAY);

        var result = Search(Request([this.HomeStart()], "*.txt") with { Order = FileSearchOrder.NEWEST_FIRST });

        Assert.That(result.Hits.Select(hit => hit.DisplayPath), Is.EqualTo(new[] { "~/a/z.txt", "~/b.txt", "~/c.txt" }));
    }

    [Test]
    public async Task AnExpiredTimeBudgetEndsTheSearchAndSaysSo()
    {
        await this.WriteFileAsync(["notes.txt"]);

        var result = LocalFileSearch.Search(Request([this.HomeStart()], "*.txt"), new CancellationToken(canceled: true), CancellationToken.None);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(result.TimeBudgetExpired, Is.True);
            Assert.That(result.Hits, Is.Empty);
            Assert.That(result.HasMore, Is.False, "Whether more files exist is unknown, so the search does not claim it.");
        }
    }

    [Test]
    public async Task CancellingTheSearchEndsItWithAnException()
    {
        await this.WriteFileAsync(["notes.txt"]);
        var request = Request([this.HomeStart()], "*.txt");
        var cancelledToken = new CancellationToken(canceled: true);

        Assert.That(() => LocalFileSearch.Search(request, CancellationToken.None, cancelledToken), Throws.InstanceOf<OperationCanceledException>());
    }

    [Test]
    public async Task AFolderInsideAnotherIsSearchedOnceUnderItsOwnLabel()
    {
        await this.WriteFileAsync(["other.pdf"]);
        await this.WriteFileAsync(["Projekte", "plan.pdf"]);
        var projects = new FileSearchRoot("Projekte", Path.Combine(this.home.FolderPath, "Projekte"), false, FileSearchRootKind.CHAT);

        var result = Search(Request([this.HomeStart(), new FileSearchStart(projects, projects.FolderPath)], "*.pdf"));

        Assert.That(result.Hits.Select(hit => hit.DisplayPath), Is.EqualTo(new[] { "~/other.pdf", "Projekte/plan.pdf" }));
    }

    [Test]
    public async Task ASearchInASubfolderShowsThePathFromTheFolderToSearch()
    {
        await this.WriteFileAsync(["Dokumente", "Rechnungen", "2025-03.pdf"]);
        await this.WriteFileAsync(["elsewhere.pdf"]);
        Assert.That(FileSearchRoots.TryResolveStart(this.home, "Dokumente", [], out var start, out _), Is.True);

        var result = Search(Request([start!], "*.pdf"));

        Assert.That(result.Hits.Select(hit => hit.DisplayPath), Is.EqualTo(new[] { "~/Dokumente/Rechnungen/2025-03.pdf" }));
    }

    [Test]
    public async Task FoldersWhichCannotBeReadAreCounted()
    {
        if (OperatingSystem.IsWindows())
        {
            Assert.Ignore("Taking away the right to read a folder needs an access control list on Windows.");
            return;
        }

        await this.WriteFileAsync(["readable.txt"]);
        var lockedFolder = Path.Combine(this.home.FolderPath, "locked");
        await this.WriteFileAsync(["locked", "secret.txt"]);
        File.SetUnixFileMode(lockedFolder, UnixFileMode.None);

        try
        {
            if (CanRead(lockedFolder))
                Assert.Ignore("This user reads every folder, e.g., as root.");

            var result = Search(Request([this.HomeStart()], "*.txt"));

            using (Assert.EnterMultipleScope())
            {
                Assert.That(result.Hits.Select(hit => hit.DisplayPath), Is.EqualTo(new[] { "~/readable.txt" }));
                Assert.That(result.InaccessibleFolderCount, Is.EqualTo(1));
            }
        }
        finally
        {
            File.SetUnixFileMode(lockedFolder, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
        }
    }

    private static bool CanRead(string folderPath)
    {
        try
        {
            Directory.GetFiles(folderPath);
            return true;
        }
        catch (UnauthorizedAccessException)
        {
            return false;
        }
    }

    private FileSearchStart HomeStart() => new(this.home, this.home.FolderPath);

    private static FileSearchRequest Request(IReadOnlyList<FileSearchStart> starts, string namePatterns, string exclusions = "") => new(
        starts,
        FileNamePatterns.Parse(namePatterns),
        FileExclusions.Parse(exclusions),
        null,
        null,
        FileSearchOrder.PATH,
        1);

    private static FileSearchResult Search(FileSearchRequest request) => LocalFileSearch.Search(request, CancellationToken.None, CancellationToken.None);

    private async Task<string> WriteFileAsync(string[] names, DateTime? lastModifiedUtc = null, int sizeBytes = 7)
    {
        var filePath = Path.Combine([this.home.FolderPath, ..names]);
        Directory.CreateDirectory(Path.GetDirectoryName(filePath)!);
        await File.WriteAllBytesAsync(filePath, new byte[sizeBytes]);
        if (lastModifiedUtc is { } time)
            File.SetLastWriteTimeUtc(filePath, time);

        return filePath;
    }
}