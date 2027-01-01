using System.Text.Json;

using AIStudio.Agents.Sessions;
using AIStudio.Chat;
using AIStudio.Settings;
using AIStudio.Tests.Tools.FileSearch;
using AIStudio.Tools;
using AIStudio.Tools.FileSearch;
using AIStudio.Tools.FileWriting;
using AIStudio.Tools.Rust;
using AIStudio.Tools.ToolCallingSystem;
using AIStudio.Tools.ToolCallingSystem.ToolCallingImplementations.Files;
using AIStudio.Tools.ToolCallingSystem.ToolCallingImplementations.FileWriting;

using Microsoft.Extensions.Logging.Abstractions;

namespace AIStudio.Tests.Agents.Sessions;

/// <summary>
/// Checks the folder into which a team writes its files.
/// </summary>
/// <remarks>
/// The folder lies below the data folder, which is closed to every tool for a good reason: whoever writes there changes
/// the settings of AI Studio or brings a plugin along. So these tests check above all what stays closed next to it.
/// </remarks>
[TestFixture]
[NonParallelizable]
public sealed class AgentOutputFolderTests
{
    private const string NAME = "Übersicht ä ß € ø ş ł ж 日本 한.md";

    private static readonly AgentSessionKey KEY = new(Guid.Parse("3f2b7c1e-9a4d-4e6b-8c2f-1d5e7a9b0c3d"), Guid.Parse("8a1c4e7f-2b5d-4f9a-b3c6-0e2d4f6a8b1c"));

    private string? previousDataDirectory;
    private string testRoot = string.Empty;
    private string home = string.Empty;
    private string data = string.Empty;
    private string sources = string.Empty;
    private AgentStorage storage = null!;

    private string SessionFolder => this.storage.GetSessionDirectory(KEY);

    private string OutputFolder => this.storage.GetOutputDirectory(KEY);

    [SetUp]
    public void CreateFolders()
    {
        this.testRoot = Directory.CreateTempSubdirectory("ai-studio-agent-output-").FullName;
        this.home = Directory.CreateDirectory(Path.Combine(this.testRoot, "home")).FullName;
        this.data = Directory.CreateDirectory(Path.Combine(this.home, "Library", "AI Studio", "data")).FullName;
        this.sources = Directory.CreateDirectory(Path.Combine(this.testRoot, "Quellen")).FullName;
        this.storage = new AgentStorage(NullLogger<AgentStorage>.Instance, new AgentStorageOptions { DataDirectory = this.data });
        Directory.CreateDirectory(this.SessionFolder);
        Directory.CreateDirectory(Path.Combine(this.data, "plugins"));

        // The data directory is static state of the whole application, so this fixture does not run alongside others:
        this.previousDataDirectory = SettingsManager.DataDirectory;
        SettingsManager.DataDirectory = this.data;
    }

    [TearDown]
    public void DeleteFolders()
    {
        SettingsManager.DataDirectory = this.previousDataDirectory;
        Directory.Delete(this.testRoot, true);
    }

    [Test]
    public async Task ATeamWritesIntoTheFolderOfItsSessionAndTheFirstFileCreatesIt()
    {
        var existedBefore = Directory.Exists(this.OutputFolder);

        var outcome = await WriteFileTool.WriteAsync(new WriteFileRequest($"output/Berichte/{NAME}", "Text", FileWriteMode.REFUSE), this.Access(this.ThreadOfTeam()), ToolApprovalRequirement.ALWAYS, NullLogger.Instance, CancellationToken.None);

        var path = Path.Combine(this.OutputFolder, "Berichte", NAME);
        using (Assert.EnterMultipleScope())
        {
            Assert.That(existedBefore, Is.False);
            Assert.That(outcome.File.Path, Is.EqualTo(path));
            Assert.That(await File.ReadAllTextAsync(path), Is.EqualTo("Text"));
        }
    }

    [Test]
    public void TheModelLearnsTheNameOfTheFolder()
    {
        var access = this.Access(this.ThreadOfTeam());
        var function = FileWritingToolCalls.DescribeFolders(new WriteFileTool(null!, null!, NullLogger<WriteFileTool>.Instance).GetDefinition().Function, access.Roots);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(access.Roots.WritableRoots.Select(root => root.Label), Is.EqualTo(new[] { "output" }));
            Assert.That(function?.DescriptionForLLM, Does.EndWith("- output (for the files of this task)"));
            Assert.That(function?.DescriptionForLLM, Does.Not.Contain(KEY.SessionId.ToString()));
        }
    }

    [TestCase("output/../session.json", FileWriteTargetIssue.INVALID_PATH)]
    [TestCase("Sitzung/session.json", FileWriteTargetIssue.PROTECTED_FOLDER)]
    [TestCase("Sitzung/materials/m1.json", FileWriteTargetIssue.PROTECTED_FOLDER)]
    [TestCase("Sitzung/output2/Notiz.md", FileWriteTargetIssue.PROTECTED_FOLDER)]
    [TestCase("plugins/neu/plugin.lua", FileWriteTargetIssue.PROTECTED_FOLDER)]
    [TestCase("data/settings.json", FileWriteTargetIssue.PROTECTED_FOLDER)]
    [TestCase("output/Notiz.md", FileWriteTargetIssue.NONE)]
    public void EverythingElseOfAIStudioStaysClosedEvenWhenTheWorkNamesIt(string path, FileWriteTargetIssue expectedIssue)
    {
        CreateLinkOrIgnore(() => Directory.CreateSymbolicLink(Path.Combine(this.testRoot, "Sitzung"), this.SessionFolder));
        var scope = new FileWriteScope([Path.Combine(this.testRoot, "Sitzung"), Path.Combine(this.data, "plugins"), this.data], 10, 1_000, this.OutputFolder);

        Assert.That(this.IssueOf(path, scope), Is.EqualTo(expectedIssue));
    }

    [Test]
    public void TheFolderIsClosedToEverybodyElse()
    {
        Directory.CreateDirectory(this.OutputFolder);
        var chat = new ChatThread { Folders = [ChatFolders.ReadAndWrite(this.OutputFolder)] };
        var otherWork = new FileWriteScope([this.OutputFolder], 10, 1_000, this.storage.GetOutputDirectory(KEY with { SessionId = Guid.NewGuid() }));

        this.Access(chat).TryResolveTarget("output/Notiz.md", out _, out var issueOfChat);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(issueOfChat, Is.EqualTo(FileWriteTargetIssue.PROTECTED_FOLDER), "A user who adds the folder to a chat opens nothing of AI Studio.");
            Assert.That(this.IssueOf("output/Notiz.md", otherWork), Is.EqualTo(FileWriteTargetIssue.PROTECTED_FOLDER));
        }
    }

    [TestCase("output/Notiz.md", FileWriteTargetIssue.NONE)]
    [TestCase("output/Entwurf/Notiz.md", FileWriteTargetIssue.NONE)]
    [TestCase("output/schluessel.pem", FileWriteTargetIssue.LEFT_OUT)]
    [TestCase("output/node_modules/index.js", FileWriteTargetIssue.LEFT_OUT)]
    [TestCase("output/.versteckt.md", FileWriteTargetIssue.LEFT_OUT)]
    public void TheExclusionListCountsInsideOfTheFolderOnly(string path, FileWriteTargetIssue expectedIssue) =>
        Assert.That(this.IssueOf(path, this.ScopeOfTeam(), "output/; Library/; agentWorkspaces/; *.pem; node_modules/"), Is.EqualTo(expectedIssue));

    [Test]
    public void ALinkOpensNoOtherFolderOfAIStudio()
    {
        Directory.CreateDirectory(this.OutputFolder);
        CreateLinkOrIgnore(() => Directory.CreateSymbolicLink(Path.Combine(this.OutputFolder, "Abkürzung"), Path.Combine(this.data, "plugins")));
        var issueOfLinkInside = this.IssueOf("output/Abkürzung/plugin.lua", this.ScopeOfTeam());

        Directory.Delete(this.OutputFolder, true);
        Directory.CreateSymbolicLink(this.OutputFolder, Path.Combine(this.data, "plugins"));
        var issueOfLinkedFolder = this.IssueOf("output/plugin.lua", this.ScopeOfTeam());

        using (Assert.EnterMultipleScope())
        {
            Assert.That(issueOfLinkInside, Is.EqualTo(FileWriteTargetIssue.LEADS_OUTSIDE));
            Assert.That(issueOfLinkedFolder, Is.EqualTo(FileWriteTargetIssue.PROTECTED_FOLDER));
        }
    }

    [Test]
    public void AUserMayKeepTheSessionsOnAnotherDrive()
    {
        var drive = Directory.CreateDirectory(Path.Combine(this.testRoot, "Laufwerk")).FullName;
        var sessions = Path.Combine(this.data, AgentStorage.ROOT_DIRECTORY_NAME);
        Directory.Delete(sessions, true);
        CreateLinkOrIgnore(() => Directory.CreateSymbolicLink(sessions, drive));
        Directory.CreateDirectory(this.SessionFolder);

        Assert.That(this.IssueOf("output/Notiz.md", this.ScopeOfTeam()), Is.EqualTo(FileWriteTargetIssue.NONE));
    }

    [Test]
    public async Task WhoeverChecksTheFilesReadsThemUnderTheSamePathWithoutAToolWhichWrites()
    {
        var thread = this.ThreadOfTeam();
        Dictionary<string, string> settings = new(StringComparer.Ordinal) { ["searchScope"] = nameof(FileSearchScope.CHAT_FOLDERS_ONLY), ["exclusions"] = "output/" };
        var beforeTheFirstFile = FilesRoots.Resolve(settings, thread, this.home).Roots;
        await WriteFileTool.WriteAsync(new WriteFileRequest("output/Bericht.md", "Text", FileWriteMode.REFUSE), this.Access(thread), ToolApprovalRequirement.ALWAYS, NullLogger.Instance, CancellationToken.None);

        var whoeverChecks = FilesRoots.Resolve(settings, thread, this.home).Roots;
        var whoeverWrites = FilesRoots.Resolve(settings, thread, this.home, this.Access(thread, settings)).Roots;
        var chat = FilesRoots.Resolve(settings, new ChatThread { Folders = thread.Folders }, this.home).Roots;
        var isFound = FileSearchRoots.TryResolveFile(whoeverChecks, "output/Bericht.md", ["output/"], out var file, out _);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(beforeTheFirstFile.Select(root => root.Label), Is.EqualTo(new[] { "Quellen" }));
            Assert.That(whoeverChecks.Select(root => root.Label), Is.EqualTo(new[] { "Quellen", "output" }));
            Assert.That(whoeverWrites, Is.EqualTo(whoeverChecks));
            Assert.That(chat.Select(root => root.Label), Is.EqualTo(new[] { "Quellen" }));
            Assert.That(isFound, Is.True);
            Assert.That(file?.FullPath, Is.EqualTo(Path.Combine(this.OutputFolder, "Bericht.md")));
        }
    }

    [Test]
    public void AFolderOfTheUserWithTheSameNameKeepsItAndTheOtherOneGetsANumber()
    {
        var ofUser = Directory.CreateDirectory(Path.Combine(this.testRoot, "output")).FullName;
        var thread = this.ThreadOfTeam();
        thread.Folders = [ChatFolders.Read(ofUser)];
        var access = this.Access(thread);

        access.TryResolveTarget("output/Notiz.md", out _, out var issueOfUser);
        access.TryResolveTarget("output (2)/Notiz.md", out var target, out _);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(issueOfUser, Is.EqualTo(FileWriteTargetIssue.READ_ONLY_FOLDER));
            Assert.That(target?.FullPath, Is.EqualTo(Path.Combine(this.OutputFolder, "Notiz.md")));
        }
    }

    [Test]
    public void AStoredPathToAFileOfASessionSurvivesAMoveToAnotherComputer()
    {
        var file = new WrittenFile { Path = Path.Combine(this.OutputFolder, NAME), SizeBytes = 4 };

        var json = JsonSerializer.Serialize(new ToolInvocationTrace { WrittenFiles = [file] }, WorkspaceBehaviour.JSON_OPTIONS);
        var otherData = Path.Combine(this.testRoot, "anderer Computer");
        SettingsManager.DataDirectory = otherData;
        var restored = JsonSerializer.Deserialize<ToolInvocationTrace>(json, WorkspaceBehaviour.JSON_OPTIONS)!.WrittenFiles.Single();

        using (Assert.EnterMultipleScope())
        {
            Assert.That(json, Does.Not.Contain("Library"));
            Assert.That(restored.Path, Is.EqualTo(Path.Combine(otherData, AgentStorage.ROOT_DIRECTORY_NAME, KEY.WorkspaceId.ToString(), KEY.SessionId.ToString(), "output", NAME)));
        }
    }

    private FileWriteScope ScopeOfTeam() => new([], 10, 1_000, this.OutputFolder);

    private ChatThread ThreadOfTeam() => new() { Folders = [ChatFolders.Read(this.sources)], RuntimeFileWriteScope = this.ScopeOfTeam() };

    private FileWritingAccess Access(ChatThread thread, Dictionary<string, string>? settings = null) => new(FileWritingSettings.Read(settings ?? []), thread, this.home, null, LinuxPackageType.NOT_APPLICABLE, knownContents: new KnownFileContents());

    private FileWriteTargetIssue IssueOf(string path, FileWriteScope scope, string exclusions = "")
    {
        this.Access(new ChatThread { RuntimeFileWriteScope = scope }, new(StringComparer.Ordinal) { ["exclusions"] = exclusions }).TryResolveTarget(path, out _, out var issue);
        return issue;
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