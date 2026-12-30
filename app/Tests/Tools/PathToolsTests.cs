using AIStudio.Tools;

namespace AIStudio.Tests.Tools;

/// <summary>
/// Checks where a file dialog opens for a file or a folder which was moved or renamed, and which
/// relative paths stay inside a directory.
/// </summary>
/// <remarks>
/// The native dialog cannot open a place which no longer exists and falls back to wherever it was
/// used last, which may be anywhere. The nearest folder which still exists is where the file or the
/// folder was moved from, so its new place is often close by.
///
/// A relative path which somebody else wrote, such as a model, must not lead outside of the
/// directory it is meant for, neither by its text nor through a link.
/// </remarks>
[TestFixture]
public sealed class PathToolsTests
{
    private string testRoot = string.Empty;

    [SetUp]
    public void CreateTestRoot()
    {
        this.testRoot = Path.Combine(Path.GetTempPath(), $"ai-studio-path-tools-{Guid.NewGuid():N}");
        Directory.CreateDirectory(this.testRoot);
    }

    [TearDown]
    public void DeleteTestRoot()
    {
        if (Directory.Exists(this.testRoot))
            Directory.Delete(this.testRoot, true);
    }

    [Test]
    public void AnExistingFolderOpensAsItIs()
    {
        var folder = Directory.CreateDirectory(Path.Combine(this.testRoot, "documents")).FullName;

        Assert.That(PathTools.FindNearestExistingPath(folder), Is.EqualTo(folder));
    }

    [Test]
    public void AnExistingFileOpensAsItIs()
    {
        var file = Path.Combine(this.testRoot, "report.pdf");
        File.WriteAllText(file, "report");

        Assert.That(PathTools.FindNearestExistingPath(file), Is.EqualTo(file));
    }

    [Test]
    public void AMovedFolderOpensAtItsNearestFolderWhichStillExists()
    {
        var parent = Directory.CreateDirectory(Path.Combine(this.testRoot, "projects")).FullName;
        var movedFolder = Path.Combine(parent, "2026", "documents");

        Assert.That(PathTools.FindNearestExistingPath(movedFolder), Is.EqualTo(parent), "Every parent folder counts, not only the immediate one.");
    }

    [Test]
    public void AMovedFileOpensAtItsFolder()
    {
        var file = Path.Combine(this.testRoot, "report.pdf");

        Assert.That(PathTools.FindNearestExistingPath(file), Is.EqualTo(this.testRoot));
    }

    [TestCase("")]
    [TestCase("   ")]
    [TestCase("documents/report.pdf")]
    public void APathWithoutAPlaceOpensWhereverTheDialogWants(string path)
    {
        Assert.That(PathTools.FindNearestExistingPath(path), Is.Null);
    }

    [Test]
    public void APathOfAnotherOperatingSystemOpensWhereverTheDialogWants()
    {
        var path = OperatingSystem.IsWindows() ? "/Users/somebody/documents" : @"C:\Users\somebody\documents";

        Assert.That(PathTools.FindNearestExistingPath(path), Is.Null, "A backup from another computer must not make the dialog open at a folder which happens to exist here.");
    }

    /// <summary>
    /// The last two names are the same word, once as one character and once decomposed, as file names from macOS may come.
    /// </summary>
    [TestCase("report.pdf")]
    [TestCase("Übersicht 日本.pdf")]
    [TestCase("M\u00E4rz.pdf")]
    [TestCase("Ma\u0308rz.pdf")]
    public void AFileIsFoundAtItsPath(string name)
    {
        var path = Path.Combine(this.testRoot, name);
        File.WriteAllText(path, "report");

        Assert.That(PathTools.FindTarget(path), Is.EqualTo(PathTarget.FILE));
    }

    [Test]
    public void AFolderIsFoundWithAndWithoutItsTrailingSeparator()
    {
        var path = Directory.CreateDirectory(Path.Combine(this.testRoot, "Übersicht 日本")).FullName;

        using (Assert.EnterMultipleScope())
        {
            Assert.That(PathTools.FindTarget(path), Is.EqualTo(PathTarget.FOLDER));
            Assert.That(PathTools.FindTarget(path + Path.DirectorySeparatorChar), Is.EqualTo(PathTarget.FOLDER));
        }
    }

    [Test]
    public void AMissingFileOrFolderLeavesItsFolderBehind()
    {
        var path = Path.Combine(this.testRoot, "Ma\u0308rz");

        using (Assert.EnterMultipleScope())
        {
            Assert.That(PathTools.FindTarget(path), Is.EqualTo(PathTarget.MISSING_IN_FOLDER));
            Assert.That(PathTools.FindTarget(path + Path.DirectorySeparatorChar), Is.EqualTo(PathTarget.MISSING_IN_FOLDER));
        }
    }

    /// <summary>
    /// Only the folder it was in counts, since the runtime shows that one or nothing.
    /// </summary>
    [Test]
    public void AMissingFileWhoseFolderIsMissingAsWellIsMissing() => Assert.That(PathTools.FindTarget(Path.Combine(this.testRoot, "gelöscht", "report.pdf")), Is.EqualTo(PathTarget.MISSING));

    [TestCase("Dokumente/Rechnungen")]
    [TestCase(@"Dokumente\Rechnungen")]
    [TestCase("Dokumente//Rechnungen/")]
    [TestCase("./Dokumente/Rechnungen")]
    public void ARelativePathResolvesInsideTheDirectoryWithEitherSlash(string relativePath)
    {
        var isInside = PathTools.TryResolveInsideDirectory(this.testRoot, relativePath, out var fullPath, out var issue);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(isInside, Is.True);
            Assert.That(issue, Is.EqualTo(RelativePathIssue.NONE));
            Assert.That(fullPath, Is.EqualTo(Path.Combine(this.testRoot, "Dokumente", "Rechnungen")), "Whether the folder exists is left to the caller.");
        }
    }

    [Test]
    public void AnEmptyPathNamesTheDirectoryItself()
    {
        var isInside = PathTools.TryResolveInsideDirectory(this.testRoot, string.Empty, out var fullPath, out var issue);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(isInside, Is.True);
            Assert.That(issue, Is.EqualTo(RelativePathIssue.NONE));
            Assert.That(fullPath, Is.EqualTo(this.testRoot));
        }
    }

    [Test]
    public void NamesOfSeveralScriptsKeepTheirCodePoints()
    {
        var isInside = PathTools.TryResolveInsideDirectory(this.testRoot, "Ärger ß €/é ø ş ł ж 日本 한/Ma\u0308rz", out var fullPath, out _);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(isInside, Is.True);
            Assert.That(fullPath, Is.EqualTo(Path.Combine(this.testRoot, "Ärger ß €", "é ø ş ł ж 日本 한", "Ma\u0308rz")), "The decomposed ä stays decomposed.");
        }
    }

    [TestCase("..", RelativePathIssue.PARENT_FOLDER_SEGMENT)]
    [TestCase("../outside", RelativePathIssue.PARENT_FOLDER_SEGMENT)]
    [TestCase("Dokumente/../../outside", RelativePathIssue.PARENT_FOLDER_SEGMENT)]
    [TestCase(@"Dokumente\..\..", RelativePathIssue.PARENT_FOLDER_SEGMENT)]
    [TestCase("Dokumente/..", RelativePathIssue.PARENT_FOLDER_SEGMENT)]
    [TestCase("~", RelativePathIssue.HOME_FOLDER_SHORTCUT)]
    [TestCase("~/Documents", RelativePathIssue.HOME_FOLDER_SHORTCUT)]
    [TestCase(@"~\Documents", RelativePathIssue.HOME_FOLDER_SHORTCUT)]
    [TestCase("~somebody/Documents", RelativePathIssue.HOME_FOLDER_SHORTCUT)]
    [TestCase("/etc", RelativePathIssue.ABSOLUTE_PATH)]
    [TestCase(@"\\server\share", RelativePathIssue.ABSOLUTE_PATH)]
    [TestCase("Dokumente/\0/Rechnungen", RelativePathIssue.INVALID)]
    public void APathWhichCouldLeadElsewhereIsRefused(string relativePath, RelativePathIssue expectedIssue)
    {
        var isInside = PathTools.TryResolveInsideDirectory(this.testRoot, relativePath, out var fullPath, out var issue);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(isInside, Is.False);
            Assert.That(issue, Is.EqualTo(expectedIssue));
            Assert.That(fullPath, Is.Empty);
        }
    }

    [Test]
    public void AnAbsolutePathIsRefusedEvenWhenItNamesAFolderInside()
    {
        var isInside = PathTools.TryResolveInsideDirectory(this.testRoot, Path.Combine(this.testRoot, "Dokumente"), out _, out var issue);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(isInside, Is.False, "Whoever writes an absolute path may mean another place than this directory.");
            Assert.That(issue, Is.EqualTo(RelativePathIssue.ABSOLUTE_PATH));
        }
    }

    [TestCase("Verknüpfung")]
    [TestCase("Verknüpfung/Steuer")]
    [TestCase("Verknüpfung/Steuer/gibt es nicht")]
    public void ALinkWhichLeadsOutsideIsRefusedAlsoWhenThePathGoesThroughIt(string relativePath)
    {
        var outside = Directory.CreateDirectory(Path.Combine(this.testRoot, "outside")).FullName;
        var root = Directory.CreateDirectory(Path.Combine(this.testRoot, "root")).FullName;
        Directory.CreateDirectory(Path.Combine(outside, "Steuer"));
        CreateDirectoryLinkOrIgnore(Path.Combine(root, "Verknüpfung"), outside);

        var isInside = PathTools.TryResolveInsideDirectory(root, relativePath, out var fullPath, out var issue);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(isInside, Is.False);
            Assert.That(issue, Is.EqualTo(RelativePathIssue.LEADS_OUTSIDE));
            Assert.That(fullPath, Is.Empty);
        }
    }

    [Test]
    public void ALinkWhichStaysInsideIsAccepted()
    {
        var root = Directory.CreateDirectory(Path.Combine(this.testRoot, "root")).FullName;
        var target = Directory.CreateDirectory(Path.Combine(root, "Projekte")).FullName;
        CreateDirectoryLinkOrIgnore(Path.Combine(root, "Abkürzung"), target);

        var isInside = PathTools.TryResolveInsideDirectory(root, "Abkürzung", out var fullPath, out var issue);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(isInside, Is.True);
            Assert.That(issue, Is.EqualTo(RelativePathIssue.NONE));
            Assert.That(fullPath, Is.EqualTo(Path.Combine(root, "Abkürzung")), "The path keeps the link; only its target was checked.");
        }
    }

    [Test]
    public void ALinkToAPlaceOutsideWhichDoesNotExistIsRefusedAsWell()
    {
        var root = Directory.CreateDirectory(Path.Combine(this.testRoot, "root")).FullName;
        CreateDirectoryLinkOrIgnore(Path.Combine(root, "Verwaist"), Path.Combine(this.testRoot, "gibt es nicht"));

        var isInside = PathTools.TryResolveInsideDirectory(root, "Verwaist", out _, out var issue);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(isInside, Is.False, "The target may appear later, so the link counts by where it points.");
            Assert.That(issue, Is.EqualTo(RelativePathIssue.LEADS_OUTSIDE));
        }
    }

    [Test]
    public void LinksWhichFormACycleCannotBeFollowed()
    {
        var root = Directory.CreateDirectory(Path.Combine(this.testRoot, "root")).FullName;
        CreateDirectoryLinkOrIgnore(Path.Combine(root, "a"), Path.Combine(root, "b"));
        CreateDirectoryLinkOrIgnore(Path.Combine(root, "b"), Path.Combine(root, "a"));

        var isInside = PathTools.TryResolveInsideDirectory(root, "a", out _, out var issue);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(isInside, Is.False);
            Assert.That(issue, Is.EqualTo(RelativePathIssue.INVALID));
        }
    }

    [Test]
    public void ResolvingFollowsALinkAlongThePath()
    {
        var target = Directory.CreateDirectory(Path.Combine(this.testRoot, "Ziel ä ß 日本", "Unterordner")).Parent!.FullName;
        CreateDirectoryLinkOrIgnore(Path.Combine(this.testRoot, "Abkürzung"), target);

        var resolvedPath = PathTools.ResolveLinks(Path.Combine(this.testRoot, "Abkürzung", "Unterordner", "Befund.pdf"));

        Assert.That(resolvedPath, Is.EqualTo(Path.Combine(PathTools.ResolveLinks(target), "Unterordner", "Befund.pdf")), "The file need not exist: the links before it count all the same.");
    }

    [Test]
    public void ResolvingFollowsARelativeLinkAndTheLinksAlongItsTarget()
    {
        var target = Directory.CreateDirectory(Path.Combine(this.testRoot, "a", "sub")).Parent!.FullName;
        CreateDirectoryLinkOrIgnore(Path.Combine(this.testRoot, "b"), "a");
        CreateDirectoryLinkOrIgnore(Path.Combine(this.testRoot, "c"), Path.Combine("b", "sub"));

        var resolvedPath = PathTools.ResolveLinks(Path.Combine(this.testRoot, "c", "Datei.txt"));

        Assert.That(resolvedPath, Is.EqualTo(Path.Combine(PathTools.ResolveLinks(target), "sub", "Datei.txt")), "A relative target starts at the folder of its link, and the link b along it leads on to a.");
    }

    [Test]
    public void ResolvingKeepsThePartOfAPathWhichDoesNotExist()
    {
        var resolvedPath = PathTools.ResolveLinks(Path.Combine(this.testRoot, "gibt es nicht", "Ma\u0308rz", "Datei.txt"));

        Assert.That(resolvedPath, Is.EqualTo(Path.Combine(PathTools.ResolveLinks(this.testRoot), "gibt es nicht", "Ma\u0308rz", "Datei.txt")), "Nothing below a folder which does not exist can be a link, and the name stays as written.");
    }

    [Test]
    public void ResolvingGivesUpOnLinksWhichFormACycle()
    {
        CreateDirectoryLinkOrIgnore(Path.Combine(this.testRoot, "a"), Path.Combine(this.testRoot, "b"));
        CreateDirectoryLinkOrIgnore(Path.Combine(this.testRoot, "b"), Path.Combine(this.testRoot, "a"));
        var path = Path.Combine(this.testRoot, "a", "Datei.txt");

        Assert.That(PathTools.ResolveLinks(path), Is.EqualTo(Path.GetFullPath(path)), "The path comes back with its links left in place, instead of walking in circles.");
    }

    private static void CreateDirectoryLinkOrIgnore(string linkPath, string targetPath)
    {
        try
        {
            Directory.CreateSymbolicLink(linkPath, targetPath);
        }
        catch (Exception exception) when (exception is UnauthorizedAccessException or IOException)
        {
            Assert.Ignore("Creating symbolic links needs a privilege this system does not grant.");
        }
    }
}