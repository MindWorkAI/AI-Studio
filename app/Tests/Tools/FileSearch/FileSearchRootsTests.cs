using System.Text;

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

        var rootSet = FileSearchRoots.Resolve(this.homeFolder, this.OnlyTheHomeFolder, [elsewhere, insideHome, thirdOne, japanese], []);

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
    public void FixedFoldersReplaceTheHomeFolderAndComeFirstInTheirOrder()
    {
        var data = this.CreateFolder("C", "_Data");
        var documents = this.CreateFolder("home", "Documents");
        var chatFolder = this.CreateFolder("elsewhere", "Projekte");
        var fixedFolders = FolderList.Resolve([data, "~/Documents"], this.homeFolder);

        var rootSet = FileSearchRoots.Resolve(this.homeFolder, fixedFolders, [chatFolder], []);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(rootSet.Roots.Select(root => root.Label), Is.EqualTo(new[] { "_Data", "Documents", "Projekte" }), "Without ~ among the fixed folders, the home folder is not searched.");
            Assert.That(rootSet.Roots.Select(root => root.FolderPath), Is.EqualTo(new[] { data, documents, chatFolder }));
            Assert.That(rootSet.Roots.Select(root => root.Kind), Is.EqualTo(new[] { FileSearchRootKind.FIXED, FileSearchRootKind.FIXED, FileSearchRootKind.CHAT }));
            Assert.That(rootSet.Roots.Select(root => root.IsHomeFolder), Is.All.False);
        }
    }

    [Test]
    public void AFolderOfTheChatWhichIsAFixedFolderIsSearchedOnceAsTheFixedOne()
    {
        var data = this.CreateFolder("C", "_Data");
        var otherData = this.CreateFolder("D", "_data");
        var fixedFolders = FolderList.Resolve([data, "~"], this.homeFolder);

        var rootSet = FileSearchRoots.Resolve(this.homeFolder, fixedFolders, [data + Path.DirectorySeparatorChar, this.homeFolder, otherData], []);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(rootSet.Roots.Select(root => root.Label), Is.EqualTo(new[] { "_Data", "~", "_data (2)" }));
            Assert.That(rootSet.Roots.Select(root => root.Kind), Is.EqualTo(new[] { FileSearchRootKind.FIXED, FileSearchRootKind.FIXED, FileSearchRootKind.CHAT }));
            Assert.That(rootSet.Roots.Select(root => root.IsHomeFolder), Is.EqualTo(new[] { false, true, false }));
        }
    }

    [Test]
    public void AFixedFolderWhichNamesTheHomeFolderByItsPathKeepsTheLabelOfTheHomeFolder()
    {
        var rootSet = FileSearchRoots.Resolve(this.homeFolder, FolderList.Resolve([this.homeFolder], this.homeFolder), [], []);

        Assert.That(rootSet.Roots.Select(root => root.Label), Is.EqualTo(new[] { FileSearchRoots.HOME_FOLDER_LABEL }), "The name of the home folder is the name of the user.");
    }

    [Test]
    public void AFixedFolderWhichCannotBeSearchedHereIsReportedAndNotSearched()
    {
        var missing = Path.Combine(this.testRoot, "gone");
        var otherSystem = OperatingSystem.IsWindows() ? "/Users/Shared" : @"C:\_Data";
        const string MISSING_VARIABLE = "%AI_STUDIO_TEST_VARIABLE_WHICH_IS_NEVER_SET%";
        var fixedFolders = FolderList.Resolve([missing, otherSystem, MISSING_VARIABLE, "~"], this.homeFolder);

        var rootSet = FileSearchRoots.Resolve(this.homeFolder, fixedFolders, [], []);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(rootSet.Roots.Select(root => root.Label), Is.EqualTo(new[] { "~" }));
            Assert.That(rootSet.MissingFixedFolders.Select(folder => folder.Text), Is.EqualTo(new[] { missing, otherSystem, MISSING_VARIABLE }));
            Assert.That(rootSet.MissingFixedFolders.Select(folder => folder.Issue), Is.EqualTo(new[] { FolderListEntryIssue.NONE, FolderListEntryIssue.NO_PATH_OF_THIS_SYSTEM, FolderListEntryIssue.VARIABLE_NOT_SET }));
            Assert.That(rootSet.MissingFolders, Is.Empty, "This list holds the folders of the chat.");
        }
    }

    [Test]
    public void TheExclusionsLeaveOutAFixedFolderButNeverTheHomeFolder()
    {
        var finances = this.CreateFolder("home", "Finanzen");
        var decomposed = this.CreateFolder("C", "Pra\u0308sentationen");
        var fixedFolders = FolderList.Resolve(["~", "~/Finanzen", decomposed], this.homeFolder);

        var rootSet = FileSearchRoots.Resolve(this.homeFolder, fixedFolders, [], FileExclusions.Parse("home/; *finanzen*/; *präsentation*/"));

        using (Assert.EnterMultipleScope())
        {
            Assert.That(rootSet.Roots.Select(root => root.Label), Is.EqualTo(new[] { "~" }));
            Assert.That(rootSet.ExcludedFixedFolders.Select(folder => folder.FullPath), Is.EqualTo(new[] { finances, decomposed }));
            Assert.That(rootSet.ExcludedFolders, Is.Empty, "This list holds the folders of the chat.");
        }
    }

    [Test]
    public void WithoutAnyFolderNothingIsSearched()
    {
        var rootSet = FileSearchRoots.Resolve(this.homeFolder, [], [], []);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(rootSet.Roots, Is.Empty);
            Assert.That(rootSet.MissingFixedFolders, Is.Empty);
            Assert.That(rootSet.ExcludedFixedFolders, Is.Empty);
        }
    }

    [Test]
    public void AFolderTheChatNamesTwiceIsSearchedOnce()
    {
        var folder = this.CreateFolder("elsewhere", "Projekte");

        var rootSet = FileSearchRoots.Resolve(this.homeFolder, this.OnlyTheHomeFolder, [folder, folder + Path.DirectorySeparatorChar, this.homeFolder], []);

        Assert.That(rootSet.Roots.Select(root => root.Label), Is.EqualTo(new[] { "~", "Projekte" }));
    }

    [Test]
    public void WithoutTheHomeFolderOnlyTheFoldersOfTheChatAreSearched()
    {
        var folder = this.CreateFolder("elsewhere", "Projekte");

        var rootSet = FileSearchRoots.Resolve(this.homeFolder, [], [folder], []);

        Assert.That(rootSet.Roots.Select(root => root.Label), Is.EqualTo(new[] { "Projekte" }));
    }

    [Test]
    public void AFolderOfTheChatWhichIsTheHomeFolderKeepsTheLabelOfTheHomeFolder()
    {
        var rootSet = FileSearchRoots.Resolve(this.homeFolder, [], [this.homeFolder], []);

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

        var rootSet = FileSearchRoots.Resolve(this.homeFolder, this.OnlyTheHomeFolder, [missing, RELATIVE], []);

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

        var rootSet = FileSearchRoots.Resolve(this.homeFolder, this.OnlyTheHomeFolder, [excludedInsideHome, decomposedInsideHome, projects, outsideByItsOwnName, outsideBelowAnExcludedName], exclusions);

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
            Assert.That(FileSearchRoots.Resolve(this.homeFolder, this.OnlyTheHomeFolder, [], exclusions).Roots.Select(root => root.Label), Is.EqualTo(new[] { "~" }));
        }
    }

    [TestCase(null)]
    [TestCase("")]
    public void WithoutASubfolderTheSearchBeginsInTheFolderItself(string? subfolder)
    {
        var root = new FileSearchRoot("~", this.homeFolder, true, FileSearchRootKind.FIXED);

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
        var root = new FileSearchRoot("~", this.homeFolder, true, FileSearchRootKind.FIXED);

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
        var root = new FileSearchRoot("~", this.homeFolder, true, FileSearchRootKind.FIXED);

        var canStart = FileSearchRoots.TryResolveStart(root, subfolder, FileExclusions.Parse("*finanzen*/"), out var start, out var issue);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(canStart, Is.False);
            Assert.That(issue, Is.EqualTo(expectedIssue));
            Assert.That(start, Is.Null);
        }
    }

    [TestCase("~/Verträge ä ß €/é ø ş ł ж 日本 한.pdf")]
    [TestCase(@"~\Verträge ä ß €\é ø ş ł ж 日本 한.pdf")]
    public void APathWithTheLabelOfAFolderNamesTheFileInside(string path)
    {
        var contract = this.CreateFile("home", "Verträge ä ß €", "é ø ş ł ж 日本 한.pdf");
        var root = this.HomeRoot;

        var isFile = FileSearchRoots.TryResolveFile([root], path, [], out var file, out var issue);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(isFile, Is.True);
            Assert.That(issue, Is.EqualTo(FileSearchFileIssue.NONE));
            Assert.That(file?.Root, Is.EqualTo(root));
            Assert.That(file?.FullPath, Is.EqualTo(contract));
            Assert.That(file?.DisplayPath, Is.EqualTo("~/Verträge ä ß €/é ø ş ł ж 日本 한.pdf"), "The model gets the path back as Find Files writes it.");
        }
    }

    [Test]
    public void OfTwoLabelsWhichFitTheLongestWins()
    {
        var fileSystemRoot = new FileSearchRoot("/", this.CreateFolder("system"), false, FileSearchRootKind.FIXED);
        var secondRoot = new FileSearchRoot("/ (2)", this.CreateFolder("second"), false, FileSearchRootKind.CHAT);
        var note = this.CreateFile("second", "Notiz.txt");
        this.CreateFile("system", "Notiz.txt");

        var isFile = FileSearchRoots.TryResolveFile([fileSystemRoot, secondRoot], "/ (2)/Notiz.txt", [], out var file, out _);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(isFile, Is.True);
            Assert.That(file?.FullPath, Is.EqualTo(note), "The label / fits every path which begins with a slash, but leaves the others alone.");
            Assert.That(file?.DisplayPath, Is.EqualTo("/ (2)/Notiz.txt"));
        }
    }

    [TestCase("/", "/Notiz.txt", "/Notiz.txt")]
    [TestCase("C:", "C:/Notiz.txt", "C:/Notiz.txt")]
    [TestCase("C:", @"C:\Notiz.txt", "C:/Notiz.txt")]
    [TestCase("Projekte (2)", "Projekte (2)/Notiz.txt", "Projekte (2)/Notiz.txt")]
    public void TheLabelsOfTheRootOfADriveAndOfASecondFolderWithTheSameNameWork(string label, string path, string displayPath)
    {
        var folder = this.CreateFolder("folder");
        var note = this.CreateFile("folder", "Notiz.txt");

        var isFile = FileSearchRoots.TryResolveFile([new FileSearchRoot(label, folder, false, FileSearchRootKind.FIXED)], path, [], out var file, out _);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(isFile, Is.True);
            Assert.That(file?.FullPath, Is.EqualTo(note));
            Assert.That(file?.DisplayPath, Is.EqualTo(displayPath));
        }
    }

    [TestCase("Projekte/Notiz.txt")]
    [TestCase("~Notiz.txt")]
    [TestCase("Notiz.txt")]
    [TestCase("")]
    public void APathWithoutTheLabelOfAFolderNamesNoFile(string path)
    {
        this.CreateFile("home", "Notiz.txt");

        var isFile = FileSearchRoots.TryResolveFile([this.HomeRoot], path, [], out var file, out var issue);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(isFile, Is.False);
            Assert.That(issue, Is.EqualTo(FileSearchFileIssue.UNKNOWN_FOLDER));
            Assert.That(file, Is.Null);
        }
    }

    [TestCase("~/../elsewhere/Notiz.txt", FileSearchFileIssue.INVALID_PATH)]
    [TestCase("~//etc/hosts", FileSearchFileIssue.INVALID_PATH)]
    [TestCase("~/~/Notiz.txt", FileSearchFileIssue.INVALID_PATH)]
    [TestCase("~/Fehlt.txt", FileSearchFileIssue.NOT_FOUND)]
    [TestCase("~/Fehlt/Notiz.txt", FileSearchFileIssue.NOT_FOUND)]
    [TestCase("~", FileSearchFileIssue.NOT_A_FILE)]
    [TestCase("~/Dokumente", FileSearchFileIssue.NOT_A_FILE)]
    [TestCase("~/.config/app.json", FileSearchFileIssue.LEFT_OUT)]
    [TestCase("~/.env", FileSearchFileIssue.LEFT_OUT)]
    [TestCase("~/Finanzen/2025/Steuer.pdf", FileSearchFileIssue.LEFT_OUT)]
    [TestCase("~/Dokumente/id_ed25519", FileSearchFileIssue.LEFT_OUT)]
    [TestCase("~/Dokumente/Thumbs.db", FileSearchFileIssue.LEFT_OUT)]
    public void APathToAFileTheToolsMayNotReadIsRefused(string path, FileSearchFileIssue expectedIssue)
    {
        this.CreateFile("elsewhere", "Notiz.txt");
        this.CreateFile("home", ".config", "app.json");
        this.CreateFile("home", ".env");
        this.CreateFile("home", "Finanzen", "2025", "Steuer.pdf");
        this.CreateFile("home", "Dokumente", "id_ed25519");
        this.CreateFile("home", "Dokumente", "Thumbs.db");
        var exclusions = FileExclusions.Parse($"{FileExclusions.DEFAULT_PATTERNS}\n*finanzen*/");

        var isFile = FileSearchRoots.TryResolveFile([this.HomeRoot], path, exclusions, out var file, out var issue);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(isFile, Is.False);
            Assert.That(issue, Is.EqualTo(expectedIssue));
            Assert.That(file, Is.Null);
        }
    }

    [Test]
    public void ALinkWhichLeadsOutOfTheFolderOpensNothing()
    {
        this.CreateFile("elsewhere", "Notiz.txt");
        CreateLinkOrIgnore(() => Directory.CreateSymbolicLink(Path.Combine(this.homeFolder, "Abkürzung"), Path.Combine(this.testRoot, "elsewhere")));

        var isFile = FileSearchRoots.TryResolveFile([this.HomeRoot], "~/Abkürzung/Notiz.txt", [], out _, out var issue);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(isFile, Is.False);
            Assert.That(issue, Is.EqualTo(FileSearchFileIssue.LEADS_OUTSIDE));
        }
    }

    [Test]
    public void ALinkToAnExcludedFileOpensNothing()
    {
        var key = this.CreateFile("home", ".ssh", "id_ed25519");
        CreateLinkOrIgnore(() => File.CreateSymbolicLink(Path.Combine(this.homeFolder, "Notizen.txt"), key));

        var isFile = FileSearchRoots.TryResolveFile([this.HomeRoot], "~/Notizen.txt", FileExclusions.Parse(FileExclusions.DEFAULT_PATTERNS), out _, out var issue);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(isFile, Is.False, "Find Files lists the link by its own name, but reading it would read the key.");
            Assert.That(issue, Is.EqualTo(FileSearchFileIssue.LEFT_OUT));
        }
    }

    [Test]
    public void ALinkWhichStaysInsideTheFolderOpensItsTarget()
    {
        var report = this.CreateFile("home", "Berichte", "Bericht.pdf");
        CreateLinkOrIgnore(() => File.CreateSymbolicLink(Path.Combine(this.homeFolder, "Aktuell.pdf"), report));

        var isFile = FileSearchRoots.TryResolveFile([this.HomeRoot], "~/Aktuell.pdf", [], out var file, out _);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(isFile, Is.True);
            Assert.That(file?.DisplayPath, Is.EqualTo("~/Aktuell.pdf"), "The model keeps the name it knows.");
        }
    }

    [Test]
    public void AComposedNameFindsTheFileWhoseNameIsDecomposed()
    {
        var report = this.CreateFile("home", "Ma\u0308rz", "Beri\u0301cht.pdf");

        var isFile = FileSearchRoots.TryResolveFile([this.HomeRoot], "~/M\u00e4rz/Ber\u00edcht.pdf", [], out var file, out var issue);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(isFile, Is.True, "macOS keeps names decomposed, while a model writes them composed.");
            Assert.That(issue, Is.EqualTo(FileSearchFileIssue.NONE));
            Assert.That(File.Exists(file?.FullPath), Is.True);
            Assert.That(file?.FullPath.Normalize(NormalizationForm.FormC), Is.EqualTo(report.Normalize(NormalizationForm.FormC)));
        }
    }

    [Test]
    public void ADecomposedLabelFitsAComposedPath()
    {
        var root = new FileSearchRoot("A\u0308rzte", this.CreateFolder("A\u0308rzte"), false, FileSearchRootKind.CHAT);
        this.CreateFile("A\u0308rzte", "Befund.pdf");

        var isFile = FileSearchRoots.TryResolveFile([root], "\u00c4rzte/Befund.pdf", [], out var file, out _);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(isFile, Is.True);
            Assert.That(file?.Root, Is.EqualTo(root));
        }
    }

    /// <summary>
    /// The fixed folders by default: the home folder alone.
    /// </summary>
    private IReadOnlyList<FolderListEntry> OnlyTheHomeFolder => FolderList.Resolve([FolderList.HOME_FOLDER], this.homeFolder);

    private FileSearchRoot HomeRoot => new("~", this.homeFolder, true, FileSearchRootKind.FIXED);

    private string CreateFolder(params string[] names) => Directory.CreateDirectory(Path.Combine([this.testRoot, ..names])).FullName;

    private string CreateFile(params string[] names)
    {
        var filePath = Path.Combine([this.testRoot, ..names]);
        Directory.CreateDirectory(Path.GetDirectoryName(filePath)!);
        File.WriteAllText(filePath, "-");
        return filePath;
    }

    private static void CreateLinkOrIgnore(Action createLink)
    {
        try
        {
            createLink();
        }
        catch (Exception exception) when (exception is UnauthorizedAccessException or IOException)
        {
            Assert.Ignore("Creating symbolic links needs a privilege this system does not grant.");
        }
    }
}