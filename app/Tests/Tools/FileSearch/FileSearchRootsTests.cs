using AIStudio.Tools;
using AIStudio.Tools.FileSearch;

namespace AIStudio.Tests.Tools.FileSearch;

/// <summary>
/// Checks which folders the file search looks in, under which labels, and where inside them it may
/// begin.
/// </summary>
[TestFixture]
public sealed class FileSearchRootsTests
{
    private string testRoot = string.Empty;
    private string homeFolder = string.Empty;

    [SetUp]
    public void CreateTestRoot()
    {
        this.testRoot = Path.Combine(Path.GetTempPath(), $"ai-studio-file-search-roots-{Guid.NewGuid():N}");
        this.homeFolder = Directory.CreateDirectory(Path.Combine(this.testRoot, "home")).FullName;
    }

    [TearDown]
    public void DeleteTestRoot()
    {
        if (Directory.Exists(this.testRoot))
            Directory.Delete(this.testRoot, true);
    }

    [Test]
    public void TheHomeFolderComesFirstAndTheFoldersOfTheChatFollowUnderTheirNames()
    {
        var elsewhere = this.CreateFolder("elsewhere", "Projekte");
        var insideHome = this.CreateFolder("home", "Dokumente", "Projekte");
        var thirdOne = this.CreateFolder("other", "projekte");
        var japanese = this.CreateFolder("other", "日本 한 ж");

        var rootSet = FileSearchRoots.Resolve(this.homeFolder, true, [elsewhere, insideHome, thirdOne, japanese], []);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(rootSet.Roots.Select(root => root.Label), Is.EqualTo(new[] { "~", "Projekte", "Projekte (2)", "projekte (3)", "日本 한 ж" }), "Labels which differ in case only would confuse the model.");
            Assert.That(rootSet.Roots.Select(root => root.FolderPath), Is.EqualTo(new[] { this.homeFolder, elsewhere, insideHome, thirdOne, japanese }));
            Assert.That(rootSet.Roots.Select(root => root.IsHomeFolder), Is.EqualTo(new[] { true, false, false, false, false }));
            Assert.That(rootSet.MissingFolders, Is.Empty);
            Assert.That(rootSet.ExcludedFolders, Is.Empty);
        }
    }

    [Test]
    public void AFolderTheChatNamesTwiceIsSearchedOnce()
    {
        var folder = this.CreateFolder("elsewhere", "Projekte");

        var rootSet = FileSearchRoots.Resolve(this.homeFolder, true, [folder, folder + Path.DirectorySeparatorChar, this.homeFolder], []);

        Assert.That(rootSet.Roots.Select(root => root.Label), Is.EqualTo(new[] { "~", "Projekte" }));
    }

    [Test]
    public void WithoutTheHomeFolderOnlyTheFoldersOfTheChatAreSearched()
    {
        var folder = this.CreateFolder("elsewhere", "Projekte");

        var rootSet = FileSearchRoots.Resolve(this.homeFolder, false, [folder], []);

        Assert.That(rootSet.Roots.Select(root => root.Label), Is.EqualTo(new[] { "Projekte" }));
    }

    [Test]
    public void AFolderOfTheChatWhichIsTheHomeFolderKeepsTheLabelOfTheHomeFolder()
    {
        var rootSet = FileSearchRoots.Resolve(this.homeFolder, false, [this.homeFolder], []);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(rootSet.Roots.Select(root => root.Label), Is.EqualTo(new[] { FileSearchRoots.HOME_FOLDER_LABEL }), "The name of the home folder is the name of the user.");
            Assert.That(rootSet.Roots.Single().IsHomeFolder, Is.True);
        }
    }

    [Test]
    public void AMissingFolderIsReportedAndNotSearched()
    {
        var missing = Path.Combine(this.testRoot, "gone");
        const string RELATIVE = "relative/folder";

        var rootSet = FileSearchRoots.Resolve(this.homeFolder, true, [missing, RELATIVE], []);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(rootSet.Roots.Select(root => root.Label), Is.EqualTo(new[] { "~" }));
            Assert.That(rootSet.MissingFolders, Is.EqualTo(new[] { missing, RELATIVE }));
        }
    }

    [Test]
    public void ExclusionsLeaveOutAFolderInsideTheHomeFolderByAnyFolderOnTheWay()
    {
        var excludedInsideHome = this.CreateFolder("home", "Finanzen", "2025");
        var decomposedInsideHome = this.CreateFolder("home", "Pra\u0308sentationen");
        var projects = this.CreateFolder("home", "Projekte");
        var outsideByItsOwnName = this.CreateFolder("outside", "Finanzen");
        var outsideBelowAnExcludedName = this.CreateFolder("outside", "Finanzen", "2025");
        var exclusions = FileExclusions.Parse("*finanzen*/;*präsentation*/");

        var rootSet = FileSearchRoots.Resolve(this.homeFolder, true, [excludedInsideHome, decomposedInsideHome, projects, outsideByItsOwnName, outsideBelowAnExcludedName], exclusions);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(rootSet.ExcludedFolders, Is.EqualTo(new[] { excludedInsideHome, decomposedInsideHome, outsideByItsOwnName }));
            Assert.That(rootSet.Roots.Select(root => root.FolderPath), Is.EqualTo(new[] { this.homeFolder, projects, outsideBelowAnExcludedName }), "Outside of the home folder, only the name of the folder itself counts.");
        }
    }

    [Test]
    public void TheHomeFolderItselfIsNeverExcluded()
    {
        var exclusions = FileExclusions.Parse("home/");

        using (Assert.EnterMultipleScope())
        {
            Assert.That(FileSearchRoots.IsExcludedFolder(this.homeFolder, this.homeFolder, exclusions), Is.False);
            Assert.That(FileSearchRoots.Resolve(this.homeFolder, true, [], exclusions).Roots.Select(root => root.Label), Is.EqualTo(new[] { "~" }));
        }
    }

    [TestCase(null)]
    [TestCase("")]
    public void WithoutASubfolderTheSearchBeginsInTheFolderItself(string? subfolder)
    {
        var root = new FileSearchRoot("~", this.homeFolder, true);

        var canStart = FileSearchRoots.TryResolveStart(root, subfolder, [], out var start, out var issue);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(canStart, Is.True);
            Assert.That(issue, Is.EqualTo(FileSearchStartIssue.NONE));
            Assert.That(start, Is.EqualTo(new FileSearchStart(root, this.homeFolder)));
        }
    }

    [TestCase("Dokumente/Rechnungen")]
    [TestCase(@"Dokumente\Rechnungen")]
    public void ASubfolderWhichExistsIsWhereTheSearchBegins(string subfolder)
    {
        var invoices = this.CreateFolder("home", "Dokumente", "Rechnungen");
        var root = new FileSearchRoot("~", this.homeFolder, true);

        var canStart = FileSearchRoots.TryResolveStart(root, subfolder, [], out var start, out var issue);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(canStart, Is.True);
            Assert.That(issue, Is.EqualTo(FileSearchStartIssue.NONE));
            Assert.That(start?.FolderPath, Is.EqualTo(invoices));
            Assert.That(start?.Root, Is.EqualTo(root));
        }
    }

    [TestCase("Fehlt", FileSearchStartIssue.NOT_FOUND)]
    [TestCase("../elsewhere", FileSearchStartIssue.INVALID_PATH)]
    [TestCase("~/Dokumente", FileSearchStartIssue.INVALID_PATH)]
    [TestCase("/etc", FileSearchStartIssue.INVALID_PATH)]
    [TestCase(".config", FileSearchStartIssue.LEFT_OUT)]
    [TestCase(".config/app", FileSearchStartIssue.LEFT_OUT)]
    [TestCase("Finanzen/2025", FileSearchStartIssue.LEFT_OUT)]
    [TestCase("__MACOSX", FileSearchStartIssue.LEFT_OUT)]
    public void ASubfolderTheSearchWouldNeverEnterIsRefused(string subfolder, FileSearchStartIssue expectedIssue)
    {
        this.CreateFolder("home", ".config", "app");
        this.CreateFolder("home", "Finanzen", "2025");
        this.CreateFolder("home", "__MACOSX");
        this.CreateFolder("elsewhere");
        var root = new FileSearchRoot("~", this.homeFolder, true);

        var canStart = FileSearchRoots.TryResolveStart(root, subfolder, FileExclusions.Parse("*finanzen*/"), out var start, out var issue);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(canStart, Is.False);
            Assert.That(issue, Is.EqualTo(expectedIssue));
            Assert.That(start, Is.Null);
        }
    }

    private string CreateFolder(params string[] names) => Directory.CreateDirectory(Path.Combine([this.testRoot, ..names])).FullName;
}