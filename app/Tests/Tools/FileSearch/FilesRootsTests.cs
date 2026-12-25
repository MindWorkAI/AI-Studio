using System.Text.Json;

using AIStudio.Chat;
using AIStudio.Provider;
using AIStudio.Tests.Tools.ToolCalling;
using AIStudio.Tools.FileSearch;
using AIStudio.Tools.FileWriting;
using AIStudio.Tools.Rust;
using AIStudio.Tools.ToolCallingSystem;
using AIStudio.Tools.ToolCallingSystem.ToolCallingImplementations.Files;
using AIStudio.Tools.ToolCallingSystem.ToolCallingImplementations.FileWriting;

using Microsoft.Extensions.Logging.Abstractions;

namespace AIStudio.Tests.Tools.FileSearch;

/// <summary>
/// Checks that the AI finds and reads what it wrote itself: while a request offers a tool which writes files, the folder
/// for new files counts for the Files tools as well.
/// </summary>
/// <remarks>
/// The tests write below a temporary folder of their own and never into the folders of whoever runs them. Where a test
/// needs the home folder, it passes one; the whole tools search only the folders of the chat, so they never look into
/// the real one.
/// </remarks>
[TestFixture]
[NonParallelizable]
public sealed class FilesRootsTests : ToolRegistryTestBase
{
    private const string WRITE_FOLDER = "Ablage ä ß 日本";

    private string testRoot = string.Empty;
    private string home = string.Empty;
    private string projects = string.Empty;

    [SetUp]
    public void CreateTestRoot()
    {
        this.testRoot = Directory.CreateTempSubdirectory("ai-studio-files-roots-").FullName;
        this.home = Directory.CreateDirectory(Path.Combine(this.testRoot, "home")).FullName;
        this.projects = Directory.CreateDirectory(Path.Combine(this.testRoot, "Projekte")).FullName;
    }

    [TearDown]
    public void DeleteTestRoot() => Directory.Delete(this.testRoot, true);

    [Test]
    public void TheFolderForNewFilesCountsWhileTheRequestMayWriteIntoIt()
    {
        var settings = Settings(Directory.CreateDirectory(Path.Combine(this.testRoot, WRITE_FOLDER)).FullName);
        var chat = new ChatThread { Folders = [ChatFolders.Read(this.projects)] };

        var whileWriting = FilesRoots.Resolve(settings, chat, this.home, this.Writing(settings, chat)).Roots;
        var otherwise = FilesRoots.Resolve(settings, chat, this.home).Roots;

        using (Assert.EnterMultipleScope())
        {
            Assert.That(whileWriting.Select(root => root.Label), Is.EqualTo(new[] { "Projekte", WRITE_FOLDER }));
            Assert.That(whileWriting, Is.EqualTo(this.Writing(settings, chat).Roots.KnownRoots), "The path of a written file opens it for reading.");
            Assert.That(otherwise.Select(root => root.Label), Is.EqualTo(new[] { "Projekte" }), "Without a tool which writes, only the folders for reading count.");
        }
    }

    [Test]
    public void AFolderForNewFilesWhichDoesNotExistYetIsLeftOut()
    {
        var settings = Settings(Path.Combine(this.testRoot, WRITE_FOLDER));
        var chat = new ChatThread { Folders = [ChatFolders.Read(this.projects), ChatFolders.Read(Path.Combine(this.testRoot, "Weg"))] };

        var roots = FilesRoots.Resolve(settings, chat, this.home, this.Writing(settings, chat));

        using (Assert.EnterMultipleScope())
        {
            Assert.That(roots.Roots.Select(root => root.Label), Is.EqualTo(new[] { "Projekte" }), "The first file creates it, and until then, there is nothing to read.");
            Assert.That(roots.MissingFolders, Has.Count.EqualTo(1), "The result of a search still names the folder of the chat which is gone.");
        }
    }

    [Test]
    public void AFolderForNewFilesInsideOfAnotherFolderIsNotSearchedTwice()
    {
        var writeFolder = Directory.CreateDirectory(Path.Combine(this.home, "Documents", WRITE_FOLDER)).FullName;
        var note = Path.Combine(writeFolder, "Notiz.md");
        File.WriteAllText(note, "-");
        var settings = new Dictionary<string, string>(StringComparer.Ordinal) { [FileWritingSettings.WRITE_FOLDER_SETTING] = writeFolder };
        var writing = this.Writing(settings, new ChatThread());

        var roots = FilesRoots.Resolve(settings, new ChatThread(), this.home, writing).Roots;

        var isFound = FileSearchRoots.TryResolveFile(roots, writing.ResolveTarget($"~/Documents/{WRITE_FOLDER}/Notiz.md").DisplayPath, [], out var file, out _);
        using (Assert.EnterMultipleScope())
        {
            Assert.That(roots.Select(root => root.Label), Is.EqualTo(new[] { "~" }), "The home folder reaches it already.");
            Assert.That(isFound, Is.True);
            Assert.That(file?.FullPath, Is.EqualTo(note));
        }
    }

    [Test]
    public void AFolderForNewFilesBehindAHiddenFolderCountsOnItsOwn()
    {
        var writeFolder = Directory.CreateDirectory(Path.Combine(this.home, ".notizen", WRITE_FOLDER)).FullName;
        var settings = new Dictionary<string, string>(StringComparer.Ordinal) { [FileWritingSettings.WRITE_FOLDER_SETTING] = writeFolder };

        var roots = FilesRoots.Resolve(settings, new ChatThread(), this.home, this.Writing(settings, new ChatThread())).Roots;

        Assert.That(roots.Select(root => root.FolderPath), Is.EqualTo(new[] { this.home, writeFolder }), "The search of the home folder enters no hidden folder, so it would never find the files.");
    }

    [Test]
    public void AFolderForNewFilesWhichIsExcludedStaysOutOfReach()
    {
        var settings = Settings(Directory.CreateDirectory(Path.Combine(this.testRoot, "Finanzen")).FullName);
        settings["exclusions"] = "*finanzen*/";
        var chat = new ChatThread { Folders = [ChatFolders.Read(this.projects)] };

        var roots = FilesRoots.Resolve(settings, chat, this.home, this.Writing(settings, chat)).Roots;

        Assert.That(roots.Select(root => root.Label), Is.EqualTo(new[] { "Projekte" }));
    }

    [Test]
    public void WorkWithItsOwnFoldersDoesNotReadTheFolderForNewFiles()
    {
        var settings = Settings(Directory.CreateDirectory(Path.Combine(this.testRoot, WRITE_FOLDER)).FullName);
        var chat = new ChatThread { Folders = [ChatFolders.Read(this.projects)], RuntimeFileWriteScope = new([this.projects], 1, 10) };

        var roots = FilesRoots.Resolve(settings, chat, this.home, this.Writing(settings, chat)).Roots;

        Assert.That(roots.Select(root => root.Label), Is.EqualTo(new[] { "Projekte" }));
    }

    [TestCase(ToolSelectionRules.WRITE_FILE_TOOL_ID, true)]
    [TestCase(ToolSelectionRules.CREATE_DOCUMENT_TOOL_ID, true)]
    [TestCase(ToolSelectionRules.CREATE_TABLE_TOOL_ID, true)]
    [TestCase(ToolSelectionRules.CALCULATE_TOOL_ID, false)]
    public async Task TheModelLearnsAboutTheFolderOnlyNextToAToolWhichWrites(string otherToolId, bool isOffered)
    {
        this.SaveSettings(Directory.CreateDirectory(Path.Combine(this.testRoot, WRITE_FOLDER)).FullName);
        var tool = this.FindFiles();
        var context = this.ContextFor(ToolCapableProvider()) with { CandidateToolIds = new HashSet<string>(StringComparer.Ordinal) { ToolSelectionRules.FIND_FILES_TOOL_ID, otherToolId } };

        var function = await tool.ResolveFunctionAsync(tool.GetDefinition(), context);

        Assert.That(function?.DescriptionForLLM, isOffered ? Does.Contain($"- {WRITE_FOLDER} (holds the files you created)") : Is.Null, "The settings allow only the folders of the chat, and this chat has none.");
    }

    [Test]
    public async Task TheConfirmationOfASearchCoversTheSameFolders()
    {
        var writeFolder = Directory.CreateDirectory(Path.Combine(this.testRoot, WRITE_FOLDER)).FullName;
        this.SaveSettings(writeFolder);
        var arguments = DescribedToolCall.Arguments("""{"name_patterns":"*.md"}""");
        var tool = this.FindFiles();
        var chat = new ChatThread();

        var description = await tool.DescribeCallAsync(arguments, this.CallNextTo(chat, WriteFileDefinition()));
        var adjustment = await tool.GetCallAdjustmentAsync(arguments, this.CallNextTo(chat, WriteFileDefinition()));
        var result = await adjustment!.ApplyAsync(writeFolder);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(DescribedToolCall.Show(description), Does.Contain($"[{writeFolder}]"));
            Assert.That(adjustment.Folders, Is.EqualTo(new[] { writeFolder }));
            Assert.That(JsonDocument.Parse(result.ArgumentsJson!).RootElement.GetProperty("folder").GetString(), Is.EqualTo(WRITE_FOLDER));
            Assert.That(chat.Folders, Is.Empty, "The search reaches the folder already, so it does not join the chat.");
        }

        await DescribedToolCall.RefusalOf<ToolExecutionBlockedException>(tool, arguments.GetRawText(), this.CallNextTo(chat));
    }

    private static ToolDefinition WriteFileDefinition() => new WriteFileTool(null!, null!, NullLogger<WriteFileTool>.Instance).GetDefinition();

    private FindFilesTool FindFiles() => new(this.CreateToolSettingsService(), new DefaultWriteFolder(null, LinuxPackageType.NOT_APPLICABLE), null!, NullLogger<FindFilesTool>.Instance);

    /// <summary>
    /// Settings which let the AI reach only the folders of the chat, next to the folder for new files.
    /// </summary>
    /// <param name="writeFolder">The full path of the folder for new files.</param>
    private static Dictionary<string, string> Settings(string writeFolder) => new(StringComparer.Ordinal)
    {
        ["searchScope"] = nameof(FileSearchScope.CHAT_FOLDERS_ONLY),
        [FileWritingSettings.WRITE_FOLDER_SETTING] = writeFolder,
    };

    private void SaveSettings(string writeFolder) => this.SettingsManager.ConfigurationData.Tools.Settings[FilesToolSettingsFields.OWNER_ID] = Settings(writeFolder);

    private FileWritingAccess Writing(IReadOnlyDictionary<string, string> settings, ChatThread chat) => new(FileWritingSettings.Read(settings), chat, this.home, null, LinuxPackageType.NOT_APPLICABLE);

    /// <summary>
    /// What a call of Find Files would run with.
    /// </summary>
    /// <param name="chat">The chat of the call.</param>
    /// <param name="otherTools">The tools which the request offers next to Find Files.</param>
    private ToolCallDescriptionContext CallNextTo(ChatThread chat, params ToolDefinition[] otherTools) => new()
    {
        SettingsManager = this.SettingsManager,
        ChatThread = chat,
        Provider = new NoProvider(),
        ProviderConfidence = ConfidenceLevel.HIGH,
        SettingsValues = this.SettingsManager.ConfigurationData.Tools.Settings[FilesToolSettingsFields.OWNER_ID],
        OfferedToolDefinitions = otherTools,
        TimeZone = TimeZoneInfo.Utc,
    };
}