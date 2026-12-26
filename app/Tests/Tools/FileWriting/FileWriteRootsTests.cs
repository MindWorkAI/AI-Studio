using System.Text;

using AIStudio.Tests.Tools.FileSearch;
using AIStudio.Tools;
using AIStudio.Tools.FileSearch;
using AIStudio.Tools.FileWriting;
using AIStudio.Tools.Rust;

namespace AIStudio.Tests.Tools.FileWriting;

/// <summary>
/// Checks which folders the tools write into, and which file a path of a model names there.
/// </summary>
/// <remarks>
/// A mistake here lets a model write where the user never let it: over a file outside of the folder, into the settings of
/// AI Studio, or into a script which the system starts by itself.
/// </remarks>
[TestFixture]
public sealed class FileWriteRootsTests
{
    private string testRoot = string.Empty;
    private string homeFolder = string.Empty;

    [SetUp]
    public void CreateTestRoot()
    {
        this.testRoot = Path.Combine(Path.GetTempPath(), $"ai-studio-file-write-roots-{Guid.NewGuid():N}");
        this.homeFolder = Directory.CreateDirectory(Path.Combine(this.testRoot, "home")).FullName;
    }

    [TearDown]
    public void DeleteTestRoot()
    {
        if (Directory.Exists(this.testRoot))
            Directory.Delete(this.testRoot, true);
    }

    [Test]
    public void TheFoldersOfTheChatAndTheWriteFolderAreWrittenIntoButTheFixedFoldersAreNot()
    {
        this.CreateFolder("home", "Documents");
        var projects = this.CreateFolder("elsewhere", "Projekte");
        var roots = this.Resolve([projects], this.WriteFolderAt("home", "Documents", "AI Studio"));

        using (Assert.EnterMultipleScope())
        {
            Assert.That(roots.KnownRoots.Select(root => root.Label), Is.EqualTo(new[] { "~", "Projekte", "~/Documents/AI Studio" }));
            Assert.That(roots.WritableRoots.Select(root => root.Label), Is.EqualTo(new[] { "Projekte", "~/Documents/AI Studio" }), "The write folder carries the path under which the Files tools find its files.");
            Assert.That(roots.WriteFolder?.Kind, Is.EqualTo(FileSearchRootKind.WRITE));
            Assert.That(roots.WriteFolderIssue, Is.EqualTo(WriteFolderIssue.NONE), "The folder does not exist yet, but the first file creates it.");
        }
    }

    [Test]
    public void AWriteFolderOutsideOfTheSearchedFoldersGetsItsNameAsItsLabel()
    {
        var projects = this.CreateFolder("elsewhere", "AI Studio");
        var writeFolder = this.WriteFolderAt("other", "AI Studio");
        this.CreateFolder("other");

        var roots = this.Resolve([projects], writeFolder);

        Assert.That(roots.WritableRoots.Select(root => root.Label), Is.EqualTo(new[] { "AI Studio", "AI Studio (2)" }));
    }

    [Test]
    public void AFixedFolderWhichTheUserAlsoChoseForTheChatIsWrittenInto()
    {
        var roots = this.Resolve([this.homeFolder], null);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(roots.WritableRoots.Select(root => root.Label), Is.EqualTo(new[] { "~" }));
            Assert.That(roots.WriteFolderIssue, Is.EqualTo(WriteFolderIssue.NOT_SET));
        }
    }

    [Test]
    public void AWriteFolderWhichIsAFolderOfTheChatCountsOnce()
    {
        var projects = this.CreateFolder("elsewhere", "Projekte");
        var roots = this.Resolve([projects], this.WriteFolderAt("elsewhere", "Projekte"));

        using (Assert.EnterMultipleScope())
        {
            Assert.That(roots.WritableRoots.Select(root => root.FolderPath), Is.EqualTo(new[] { projects }));
            Assert.That(roots.WriteFolder?.FolderPath, Is.EqualTo(projects));
        }
    }

    [Test]
    public void AFolderOfTheChatForReadingOnlyIsKnownButNotWrittenInto()
    {
        var reading = this.CreateFolder("elsewhere", "Quellen ä 日本");
        var writing = this.CreateFolder("elsewhere", "Projekte");
        var roots = this.ResolveChatFolders([ChatFolders.Read(reading), ChatFolders.ReadAndWrite(writing)], null);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(roots.KnownRoots.Select(root => root.Label), Is.EqualTo(new[] { "~", "Quellen ä 日本", "Projekte" }));
            Assert.That(roots.WritableRoots.Select(root => root.Label), Is.EqualTo(new[] { "Projekte" }));
            Assert.That(this.IssueOf(roots, "Quellen ä 日本/Notiz.md"), Is.EqualTo(FileWriteTargetIssue.READ_ONLY_FOLDER));
            Assert.That(this.IssueOf(roots, "Quellen ä 日本/neu/Notiz.md"), Is.EqualTo(FileWriteTargetIssue.READ_ONLY_FOLDER));
            Assert.That(this.IssueOf(roots, "Projekte/Notiz.md"), Is.EqualTo(FileWriteTargetIssue.NONE));
        }
    }

    [Test]
    public void TheInnermostFolderOfTheChatDecides()
    {
        var outer = this.CreateFolder("elsewhere", "Projekte");
        var middle = this.CreateFolder("elsewhere", "Projekte", "Quellen");
        var inner = this.CreateFolder("elsewhere", "Projekte", "Quellen", "Entwürfe");
        var roots = this.ResolveChatFolders([ChatFolders.ReadAndWrite(outer), ChatFolders.Read(middle), ChatFolders.ReadAndWrite(inner)], null);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(this.IssueOf(roots, "Projekte/Notiz.md"), Is.EqualTo(FileWriteTargetIssue.NONE));
            Assert.That(this.IssueOf(roots, "Projekte/Quellen/Notiz.md"), Is.EqualTo(FileWriteTargetIssue.READ_ONLY_FOLDER), "The label of the folder around it is no way in.");
            Assert.That(this.IssueOf(roots, "Quellen/Notiz.md"), Is.EqualTo(FileWriteTargetIssue.READ_ONLY_FOLDER));
            Assert.That(this.IssueOf(roots, "Projekte/Quellen/Entwürfe/Notiz.md"), Is.EqualTo(FileWriteTargetIssue.NONE));
            Assert.That(roots.FindWritableRoot(Path.Combine(outer, "Berichte"))?.FolderPath, Is.EqualTo(outer));
            Assert.That(roots.FindWritableRoot(Path.Combine(middle, "Archiv")), Is.Null);
            Assert.That(roots.FindWritableRoot(inner)?.FolderPath, Is.EqualTo(inner));
        }
    }

    [Test]
    public void ALinkIsNoWayIntoAFolderForReadingOnly()
    {
        var writing = this.CreateFolder("elsewhere", "Projekte");
        var reading = this.CreateFolder("elsewhere", "Projekte", "Quellen");
        CreateLinkOrIgnore(() => Directory.CreateSymbolicLink(Path.Combine(writing, "Abkürzung"), reading));
        var roots = this.ResolveChatFolders([ChatFolders.ReadAndWrite(writing), ChatFolders.Read(reading)], null);

        Assert.That(this.IssueOf(roots, "Projekte/Abkürzung/Notiz.md"), Is.EqualTo(FileWriteTargetIssue.READ_ONLY_FOLDER));
    }

    [Test]
    public void TheWriteFolderIsNotWrittenIntoWhileTheChatOnlyReadsIt()
    {
        var folder = this.CreateFolder("elsewhere", "Ablage");
        var closed = this.ResolveChatFolders([ChatFolders.Read(folder)], this.WriteFolderAt("elsewhere", "Ablage"));
        var around = this.ResolveChatFolders([ChatFolders.Read(this.CreateFolder("elsewhere"))], this.WriteFolderAt("elsewhere", "Ablage"));

        using (Assert.EnterMultipleScope())
        {
            Assert.That(closed.WritableRoots, Is.Empty, "What the user chose for this chat comes before the settings.");
            Assert.That(this.IssueOf(closed, "Ablage/Notiz.md"), Is.EqualTo(FileWriteTargetIssue.READ_ONLY_FOLDER));
            Assert.That(this.IssueOf(around, "elsewhere/Ablage/Notiz.md"), Is.EqualTo(FileWriteTargetIssue.NONE), "A folder around the write folder does not close it.");
            Assert.That(this.IssueOf(around, "elsewhere/Notiz.md"), Is.EqualTo(FileWriteTargetIssue.READ_ONLY_FOLDER));
        }
    }

    [Test]
    public void TheListOfAChatBeginsWithTheFoldersOfTheSettings()
    {
        this.CreateFolder("home", "Documents");
        var writeFolder = this.WriteFolderAt("home", "Documents", "AI Studio");
        var writeFolderPath = Path.Combine(this.homeFolder, "Documents", "AI Studio");
        var projects = ChatFolders.ReadAndWrite(this.CreateFolder("elsewhere", "Projekte"));
        var roots = this.ResolveChatFolders([projects], writeFolder);
        var chosenHome = ChatFolders.ReadAndWrite(this.homeFolder);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(roots.FindFoldersOfSettings(readsFiles: true, writesFiles: true, [projects]), Is.EqualTo(new[] { ChatFolders.Read(this.homeFolder), ChatFolders.ReadAndWrite(writeFolderPath) }));
            Assert.That(roots.FindFoldersOfSettings(readsFiles: true, writesFiles: false, [projects]), Is.EqualTo(new[] { ChatFolders.Read(this.homeFolder) }));
            Assert.That(roots.FindFoldersOfSettings(readsFiles: false, writesFiles: true, [projects]), Is.EqualTo(new[] { ChatFolders.ReadAndWrite(writeFolderPath) }));
            Assert.That(this.ResolveChatFolders([chosenHome], writeFolder).FindFoldersOfSettings(readsFiles: true, writesFiles: true, [chosenHome]), Is.EqualTo(new[] { ChatFolders.ReadAndWrite(writeFolderPath) }), "The home folder shows once, with the right it has in the chat.");
            Assert.That(this.ResolveChatFolders([], this.WriteFolderAt("home")).FindFoldersOfSettings(readsFiles: true, writesFiles: true, []), Is.EqualTo(new[] { ChatFolders.ReadAndWrite(this.homeFolder) }), "A fixed folder which is the write folder as well shows once.");
        }
    }

    [Test]
    public void AWriteFolderOutOfReachSaysWhy()
    {
        var exclusions = FileExclusions.Parse("*finanzen*/");

        using (Assert.EnterMultipleScope())
        {
            Assert.That(this.Resolve([], this.WriteFolderAt("usb-stick", "AI Studio")).WriteFolderIssue, Is.EqualTo(WriteFolderIssue.MISSING), "Creating the folder of a drive which is not connected would write to the wrong place.");
            Assert.That(this.Resolve([], this.WriteFolderAt("home", "Finanzen"), exclusions).WriteFolderIssue, Is.EqualTo(WriteFolderIssue.EXCLUDED));
            Assert.That(this.Resolve([], FolderList.Resolve(OperatingSystem.IsWindows() ? "/data" : @"C:\Data", this.homeFolder)).WriteFolderIssue, Is.EqualTo(WriteFolderIssue.NOT_ON_THIS_COMPUTER));
        }
    }

    [Test]
    public void TheDefaultWriteFolderLiesInTheDocuments()
    {
        var defaultPath = WriteFolder.FindDefault(LinuxPackageType.NOT_APPLICABLE).FullPath;

        using (Assert.EnterMultipleScope())
        {
            Assert.That(defaultPath, Does.EndWith("AI Studio"));
            Assert.That(WriteFolder.FindDefault(LinuxPackageType.APP_IMAGE, Path.Combine(this.homeFolder, "Dokumente")).FullPath, Is.EqualTo(Path.Combine(this.homeFolder, "Dokumente", "AI Studio")), "The first file creates the folder.");
            Assert.That(WriteFolder.FindDefault(LinuxPackageType.APP_IMAGE, string.Empty).FullPath, Is.Null, "The system names no documents folder.");
            Assert.That(WriteFolder.Resolve("~/Berichte", defaultPath, this.homeFolder)?.FullPath, Is.EqualTo(Path.Combine(this.homeFolder, "Berichte")));
            Assert.That(WriteFolder.Resolve(" ", defaultPath, this.homeFolder)?.FullPath, Is.EqualTo(defaultPath));
            Assert.That(WriteFolder.Resolve(null, null, this.homeFolder), Is.Null);
        }
    }

    [Test]
    public void AFlatpakHasADefaultWriteFolderWhenItMayWriteThere()
    {
        if (FlatpakSandbox.IsStandIn(this.homeFolder))
        {
            Assert.Ignore("The temporary folder of this computer lives in memory, like the stand-ins of a sandbox.");
            return;
        }

        var documents = this.CreateFolder("home", "Dokumente ä 日本");
        var withoutFolder = WriteFolder.FindDefault(LinuxPackageType.FLATPAK, documents);

        var writeFolder = this.CreateFolder("home", "Dokumente ä 日本", "AI Studio");
        var withFolder = WriteFolder.FindDefault(LinuxPackageType.FLATPAK, documents);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(withoutFolder, Is.EqualTo(new DefaultWriteFolder(null, LinuxPackageType.FLATPAK)), "Flatpak creates the folder along with the right to write there, and the documents folder may be a stand-in.");
            Assert.That(withFolder, Is.EqualTo(new DefaultWriteFolder(writeFolder, LinuxPackageType.FLATPAK)));
            Assert.That(Directory.GetFileSystemEntries(writeFolder), Is.Empty, "Trying it out leaves nothing behind.");
        }
    }

    [Test]
    public void AFlatpakHasNoDefaultWriteFolderWithoutTheRightToWriteThere()
    {
        if (OperatingSystem.IsWindows() || Environment.UserName is "root")
        {
            Assert.Ignore("Only the rights of a folder on macOS and Linux keep AI Studio from writing, and never the administrator.");
            return;
        }

        var writeFolder = this.CreateFolder("home", "Dokumente", "AI Studio");
        File.SetUnixFileMode(writeFolder, UnixFileMode.UserRead | UnixFileMode.UserExecute);
        try
        {
            Assert.That(WriteFolder.FindDefault(LinuxPackageType.FLATPAK, Path.Combine(this.homeFolder, "Dokumente")).FullPath, Is.Null);
        }
        finally
        {
            File.SetUnixFileMode(writeFolder, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
        }
    }

    [TestCase("Projekte/Notiz.md", "Notiz.md")]
    [TestCase(@"Projekte\Berichte ä ß €\é ø ş ł ж 日本 한.md", "Berichte ä ß €", "é ø ş ł ж 日本 한.md")]
    [TestCase("Projekte/neu/noch neuer/Notiz.md", "neu", "noch neuer", "Notiz.md")]
    public void AFileWhichDoesNotExistYetIsATarget(string path, params string[] names)
    {
        var projects = this.CreateFolder("elsewhere", "Projekte");

        var target = this.Target(path, [projects], out var issue);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(issue, Is.EqualTo(FileWriteTargetIssue.NONE));
            Assert.That(target?.FullPath, Is.EqualTo(Path.Combine([projects, ..names])));
            Assert.That(target?.DisplayPath, Is.EqualTo(string.Join('/', ["Projekte", ..names])));
            Assert.That(target?.Exists, Is.False);
        }
    }

    [Test]
    public void AFileOfAWritableFolderIsATargetUnderTheLabelOfTheHomeFolderAsWell()
    {
        var projects = this.CreateFolder("home", "Projekte");
        var note = this.CreateFile("home", "Projekte", "Notiz.md");

        var target = this.Target("~/Projekte/Notiz.md", [projects], out var issue);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(issue, Is.EqualTo(FileWriteTargetIssue.NONE), "find_files wrote the path this way.");
            Assert.That(target?.FullPath, Is.EqualTo(note));
            Assert.That(target?.Exists, Is.True);
        }
    }

    [TestCase("Andere/Notiz.md", FileWriteTargetIssue.UNKNOWN_FOLDER)]
    [TestCase("Notiz.md", FileWriteTargetIssue.UNKNOWN_FOLDER)]
    [TestCase("~/Notiz.md", FileWriteTargetIssue.READ_ONLY_FOLDER)]
    [TestCase("Projekte/../Notiz.md", FileWriteTargetIssue.INVALID_PATH)]
    [TestCase(@"Projekte\..\Notiz.md", FileWriteTargetIssue.INVALID_PATH)]
    [TestCase("Projekte//etc/hosts", FileWriteTargetIssue.INVALID_PATH)]
    [TestCase("Projekte/~/Notiz.md", FileWriteTargetIssue.INVALID_PATH)]
    [TestCase("Projekte", FileWriteTargetIssue.NOT_A_FILE)]
    [TestCase("Projekte/", FileWriteTargetIssue.NOT_A_FILE)]
    [TestCase("Projekte/neu/", FileWriteTargetIssue.NOT_A_FILE)]
    [TestCase("Projekte/Ordner", FileWriteTargetIssue.NOT_A_FILE)]
    [TestCase("Projekte/Datei.txt/Notiz.md", FileWriteTargetIssue.FOLDER_IS_A_FILE)]
    [TestCase("Projekte/NUL.txt", FileWriteTargetIssue.INVALID_NAME)]
    [TestCase("Projekte/Notiz.md:geheim", FileWriteTargetIssue.INVALID_NAME)]
    [TestCase("Projekte/Notiz.md.", FileWriteTargetIssue.INVALID_NAME)]
    [TestCase("Projekte/neu /Notiz.md", FileWriteTargetIssue.INVALID_NAME)]
    [TestCase("Projekte/.gitignore", FileWriteTargetIssue.LEFT_OUT)]
    [TestCase("Projekte/.git/config", FileWriteTargetIssue.LEFT_OUT)]
    [TestCase("Projekte/schluessel.pem", FileWriteTargetIssue.LEFT_OUT)]
    [TestCase("Projekte/node_modules/index.js", FileWriteTargetIssue.LEFT_OUT)]
    public void APathWhichMayNotBeWrittenIsRefused(string path, FileWriteTargetIssue expectedIssue)
    {
        var projects = this.CreateFolder("elsewhere", "Projekte");
        this.CreateFolder("elsewhere", "Projekte", "Ordner");
        this.CreateFile("elsewhere", "Projekte", "Datei.txt");

        var target = this.Target(path, [projects], out var issue, FileExclusions.Parse(FileExclusions.DEFAULT_PATTERNS));

        using (Assert.EnterMultipleScope())
        {
            Assert.That(target, Is.Null);
            Assert.That(issue, Is.EqualTo(expectedIssue));
        }
    }

    [Test]
    public void ANameWithoutRoomForTheTemporaryFileIsRefused()
    {
        var projects = this.CreateFolder("elsewhere", "Projekte");

        this.Target($"Projekte/{new string('a', 230)}.md", [projects], out var issue);

        Assert.That(issue, Is.EqualTo(FileWriteTargetIssue.NAME_TOO_LONG));
    }

    [Test]
    public void ALinkWhichLeadsOutOfTheFolderIsNoWayOut()
    {
        var projects = this.CreateFolder("elsewhere", "Projekte");
        var outside = this.CreateFolder("outside");
        CreateLinkOrIgnore(() => Directory.CreateSymbolicLink(Path.Combine(projects, "Abkürzung"), outside));
        CreateLinkOrIgnore(() => File.CreateSymbolicLink(Path.Combine(projects, "Neu.md"), Path.Combine(outside, "Neu.md")));

        this.Target("Projekte/Abkürzung/Notiz.md", [projects], out var folderIssue);
        this.Target("Projekte/Neu.md", [projects], out var fileIssue);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(folderIssue, Is.EqualTo(FileWriteTargetIssue.LEADS_OUTSIDE));
            Assert.That(fileIssue, Is.EqualTo(FileWriteTargetIssue.LEADS_OUTSIDE), "The link leads to a file which does not exist yet, and writing would create it there.");
        }
    }

    [Test]
    public void ALinkFromAWritableFolderToOneWhichIsOnlyReadIsRefused()
    {
        var projects = this.CreateFolder("home", "Projekte");
        var taxes = this.CreateFolder("home", "Steuer");
        CreateLinkOrIgnore(() => Directory.CreateSymbolicLink(Path.Combine(projects, "Abkürzung"), taxes));

        this.Target("~/Projekte/Abkürzung/Notiz.md", [projects], out var issue);

        Assert.That(issue, Is.EqualTo(FileWriteTargetIssue.READ_ONLY_FOLDER), "The link stays inside the home folder, but leaves the folder the user chose for writing.");
    }

    [Test]
    public void WritingThroughALinkMeansTheFileItLeadsTo()
    {
        var projects = this.CreateFolder("elsewhere", "Projekte");
        var report = this.CreateFile("elsewhere", "Projekte", "Bericht-2026.md");
        CreateLinkOrIgnore(() => File.CreateSymbolicLink(Path.Combine(projects, "Bericht.md"), report));

        var target = this.Target("Projekte/Bericht.md", [projects], out _);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(target?.DisplayPath, Is.EqualTo("Projekte/Bericht.md"));
            Assert.That(target?.PhysicalPath, Is.EqualTo(PathTools.ResolveLinks(report)), "Replacing the link itself would leave the report as it was.");
            Assert.That(target?.Exists, Is.True);
        }
    }

    [Test]
    public void ALinkToAnExcludedPlaceIsRefused()
    {
        var projects = this.CreateFolder("elsewhere", "Projekte");
        var hooks = this.CreateFolder("elsewhere", "Projekte", ".git", "hooks");
        CreateLinkOrIgnore(() => Directory.CreateSymbolicLink(Path.Combine(projects, "Vorlagen"), hooks));

        this.Target("Projekte/Vorlagen/pre-commit", [projects], out var issue);

        Assert.That(issue, Is.EqualTo(FileWriteTargetIssue.LEFT_OUT), "Git runs what lies there.");
    }

    [Test]
    public void AnExistingNameCountsInTheOtherNormalizationAndANewOneIsComposed()
    {
        var projects = this.CreateFolder("elsewhere", "Projekte");
        this.CreateFile("elsewhere", "Projekte", "Ma\u0308rz", "Beri\u0301cht.md");

        var existing = this.Target("Projekte/M\u00e4rz/Ber\u00edcht.md", [projects], out _);
        var created = this.Target("Projekte/M\u00e4rz/U\u0308bersicht.md", [projects], out _);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(existing?.Exists, Is.True, "Otherwise, the user would get a second file whose name looks the same.");
            Assert.That(Path.GetFileName(created?.FullPath), Is.EqualTo("\u00dcbersicht.md"));
            Assert.That(Directory.EnumerateDirectories(projects).Count(), Is.EqualTo(1));
            Assert.That(Path.GetDirectoryName(created?.FullPath)?.Normalize(NormalizationForm.FormC), Is.EqualTo(Path.Combine(projects, "M\u00e4rz")));
        }
    }

    [Test]
    public void TheFoldersOfAIStudioAndOfTheSystemStayClosed()
    {
        var data = this.CreateFolder("home", "Library", "data");
        var systemFolder = OperatingSystem.IsWindows() ? Environment.GetFolderPath(Environment.SpecialFolder.Windows) : "/etc";

        using (Assert.EnterMultipleScope())
        {
            Assert.That(ProtectedFolders.Contain(PathTools.ResolveLinks(Path.Combine(data, "plugins", "plugin.lua")), [null, "", data]), Is.True);
            Assert.That(ProtectedFolders.Contain(PathTools.ResolveLinks(data), [data]), Is.True);
            Assert.That(ProtectedFolders.Contain(PathTools.ResolveLinks(data).ToUpperInvariant(), [data]), Is.True, "macOS and Windows open the same folder.");
            Assert.That(ProtectedFolders.Contain(PathTools.ResolveLinks(data + "-2"), [data]), Is.False);
            Assert.That(ProtectedFolders.Contain(PathTools.ResolveLinks(Path.Combine(systemFolder, "hosts")), this.homeFolder), Is.True);
            Assert.That(ProtectedFolders.Contain(PathTools.ResolveLinks(Path.Combine(this.homeFolder, "Notiz.md")), this.homeFolder), Is.False);
        }
    }

    [Test]
    public void AFolderOfTheSystemWhichTheUserChoseIsRefusedAllTheSame()
    {
        var systemFolder = OperatingSystem.IsWindows() ? Environment.GetFolderPath(Environment.SpecialFolder.Windows) : "/etc";

        this.Target($"{Path.GetFileName(systemFolder)}/ai-studio-test.md", [systemFolder], out var issue);

        Assert.That(issue, Is.EqualTo(FileWriteTargetIssue.PROTECTED_FOLDER));
    }

    private FileWriteTarget? Target(string path, IReadOnlyList<string> chatFolders, out FileWriteTargetIssue issue, IReadOnlyList<string>? exclusions = null)
    {
        FileWriteRoots.TryResolveTarget(this.Resolve(chatFolders, null, exclusions), path, exclusions ?? [], this.homeFolder, out var target, out issue);
        return target;
    }

    private FileWriteTargetIssue IssueOf(FileWriteRootSet roots, string path)
    {
        FileWriteRoots.TryResolveTarget(roots, path, [], this.homeFolder, out _, out var issue);
        return issue;
    }

    private FileWriteRootSet Resolve(IReadOnlyList<string> chatFolders, FolderListEntry? writeFolder, IReadOnlyList<string>? exclusions = null) => this.ResolveChatFolders([..chatFolders.Select(ChatFolders.ReadAndWrite)], writeFolder, exclusions);

    private FileWriteRootSet ResolveChatFolders(IReadOnlyList<ChatFolder> chatFolders, FolderListEntry? writeFolder, IReadOnlyList<string>? exclusions = null) =>
        FileWriteRoots.Resolve(this.homeFolder, FolderList.Resolve([FolderList.HOME_FOLDER], this.homeFolder), chatFolders, writeFolder, exclusions ?? []);

    private FolderListEntry? WriteFolderAt(params string[] names) => WriteFolder.Resolve(Path.Combine([this.testRoot, ..names]), null, this.homeFolder);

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