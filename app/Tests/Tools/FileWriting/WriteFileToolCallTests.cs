using System.Text.Json.Nodes;

using AIStudio.Chat;
using AIStudio.Provider;
using AIStudio.Tests.Tools.FileSearch;
using AIStudio.Tests.Tools.ToolCalling;
using AIStudio.Tools.FileWriting;
using AIStudio.Tools.Rust;
using AIStudio.Tools.ToolCallingSystem;
using AIStudio.Tools.ToolCallingSystem.ToolCallingImplementations.Files;
using AIStudio.Tools.ToolCallingSystem.ToolCallingImplementations.FileWriting;

using Microsoft.Extensions.Logging.Abstractions;

namespace AIStudio.Tests.Tools.FileWriting;

/// <summary>
/// Checks whole calls of Write File, as the tool executor runs them with the settings of the user.
/// </summary>
/// <remarks>
/// The settings name a write folder below a temporary folder and leave out the home folder, so nothing reaches the
/// folders of whoever runs the tests.
/// </remarks>
[TestFixture]
[NonParallelizable]
public sealed class WriteFileToolCallTests : ToolRegistryTestBase
{
    private string testRoot = string.Empty;
    private string writeFolder = string.Empty;
    private ChatThread chat = null!;
    private KnownFileContents known = null!;

    [SetUp]
    public void CreateTestRoot()
    {
        this.testRoot = Directory.CreateTempSubdirectory("ai-studio-write-file-calls-").FullName;
        this.writeFolder = Path.Combine(this.testRoot, "Ablage");
        this.chat = new ChatThread();
        this.known = new KnownFileContents();
        this.SettingsManager.ConfigurationData.Tools.Settings[FilesToolSettingsFields.OWNER_ID] = new(StringComparer.Ordinal)
        {
            ["searchScope"] = nameof(FileSearchScope.CHAT_FOLDERS_ONLY),
            [FileWritingSettings.WRITE_FOLDER_SETTING] = this.writeFolder,
        };
    }

    [TearDown]
    public void DeleteTestRoot() => Directory.Delete(this.testRoot, true);

    [Test]
    public async Task AWrittenFileStaysWithTheAnswerButItsContentDoesNot()
    {
        var outcome = await this.CallAsync(new() { ["path"] = "Ablage/Notiz.md", ["content"] = "Ein vertraulicher Text." }, ToolApprovalRequirement.ALWAYS);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(outcome.Trace.Status, Is.EqualTo(ToolInvocationTraceStatus.SUCCESS), outcome.Content);
            Assert.That(outcome.Trace.WrittenFiles.Single().Path, Is.EqualTo(Path.Combine(this.writeFolder, "Notiz.md")));
            Assert.That(outcome.Trace.ArgumentsJson, Does.Contain("Ablage/Notiz.md").And.Not.Contain("vertraulicher"));
            Assert.That(outcome.Content, Does.Contain("created").And.Not.Contain("vertraulicher").And.Not.Contain(this.testRoot), "Nothing repeats the content, and the model learns no full path.");
            Assert.That(outcome.RequiredProviderConfidence, Is.EqualTo(ConfidenceLevel.NONE), "The model learned nothing new.");
        }
    }

    [Test]
    public async Task ARefusedCallTellsTheModelItsCode()
    {
        Directory.CreateDirectory(this.writeFolder);
        await File.WriteAllTextAsync(Path.Combine(this.writeFolder, "Notiz.md"), "alt");

        var outcome = await this.CallAsync(new() { ["path"] = "Ablage/Notiz.md", ["content"] = "neu" }, ToolApprovalRequirement.EVERY_CALL);

        var error = JsonNode.Parse(outcome.Content)!["error"]!;
        using (Assert.EnterMultipleScope())
        {
            Assert.That(outcome.Trace.Status, Is.EqualTo(ToolInvocationTraceStatus.BLOCKED));
            Assert.That(outcome.Trace.WrittenFiles, Is.Empty);
            Assert.That(error["code"]!.GetValue<string>(), Is.EqualTo(FileWritingErrorCodes.EXISTS));
            Assert.That(error["message"]!.GetValue<string>(), Does.Contain("'Ablage/Notiz (2).md'"));
        }
    }

    [TestCase(true, "The AI has not read the file 'Ablage/Notiz.md' as it is now, so AI Studio did not overwrite it. Otherwise, changes to the file could get lost.")]
    [TestCase(false, "The AI has not read the file 'Ablage/Notiz.md' as it is now, so AI Studio did not overwrite it. Otherwise, changes to the file could get lost. The AI cannot read files in this chat, because 'Find & Read Files' is not selected or not available.")]
    public async Task TheRefusalSaysWhetherTheAICanReadTheFile(bool isReadingOffered, string expectedMessage)
    {
        Directory.CreateDirectory(this.writeFolder);
        await File.WriteAllTextAsync(Path.Combine(this.writeFolder, "Notiz.md"), "alt");
        var tool = this.CreateTool();
        var readFile = new TestTool(Definition(ToolSelectionRules.READ_FILE_TOOL_ID));
        (ToolDefinition, IToolImplementation)[] offered = isReadingOffered ? [(tool.GetDefinition(), tool), (readFile.GetDefinition(), readFile)] : [(tool.GetDefinition(), tool)];

        var outcome = await this.CreateToolExecutor().ExecuteAsync("call-1", ToolSelectionRules.WRITE_FILE_TOOL_ID, """{"path":"Ablage/Notiz.md","content":"neu","if_exists":"overwrite"}""", offered, new NoProvider(), this.chat, order: 1, confirmedRequirement: ToolApprovalRequirement.EVERY_CALL);

        var error = JsonNode.Parse(outcome.Content)!["error"]!;
        using (Assert.EnterMultipleScope())
        {
            Assert.That(outcome.Trace.Status, Is.EqualTo(ToolInvocationTraceStatus.BLOCKED));
            Assert.That(error["code"]!.GetValue<string>(), Is.EqualTo(FileWritingErrorCodes.NOT_READ));
            Assert.That(error["message"]!.GetValue<string>(), Is.EqualTo(expectedMessage));
            Assert.That(await File.ReadAllTextAsync(Path.Combine(this.writeFolder, "Notiz.md")), Is.EqualTo("alt"));
        }
    }

    [Test]
    public async Task TheConfirmationAsksAsFirmlyAsTheCallDemands()
    {
        Directory.CreateDirectory(this.writeFolder);
        await File.WriteAllTextAsync(Path.Combine(this.writeFolder, "Notiz.md"), "alt");
        await File.WriteAllTextAsync(Path.Combine(this.writeFolder, "Ungelesen.md"), "alt");
        this.known.AddReadFile(Path.Combine(this.writeFolder, "Notiz.md"));
        var tool = this.CreateTool();
        var executor = this.CreateToolExecutor();

        var requirements = new List<ToolApprovalRequirement>();
        foreach (var arguments in new[]
                 {
                     """{"path":"Ablage/Neu.md","content":"a"}""",
                     """{"path":"Ablage/Notiz.md","content":"a","if_exists":"overwrite"}""",
                     """{"path":"Ablage/Notiz.md","content":"a"}""",
                     """{"path":"Ablage/Start.bat","content":"a"}""",
                     """{"path":"Ablage/Ungelesen.md","content":"a","if_exists":"overwrite"}""",
                 })
            requirements.Add(await executor.GetCallApprovalRequirementAsync(tool.GetDefinition(), tool, arguments, this.chat, new NoProvider(), this.known, CancellationToken.None));

        Assert.That(requirements, Is.EqualTo(new[] { ToolApprovalRequirement.ALWAYS, ToolApprovalRequirement.EVERY_CALL, ToolApprovalRequirement.ALWAYS, ToolApprovalRequirement.EVERY_CALL, ToolApprovalRequirement.ALWAYS }), "The third and the last call are refused anyway, so they touch nothing.");
    }

    [Test]
    public async Task WithoutAnyFolderTheModelNeverLearnsAboutTheTool()
    {
        this.SettingsManager.ConfigurationData.Tools.Settings[FilesToolSettingsFields.OWNER_ID] = new(StringComparer.Ordinal) { ["searchScope"] = nameof(FileSearchScope.CHAT_FOLDERS_ONLY) };
        var flatpak = this.CreateTool(new DefaultWriteFolder(null, LinuxPackageType.FLATPAK));
        var flatpakWithFolder = this.CreateTool(new DefaultWriteFolder(this.writeFolder, LinuxPackageType.FLATPAK));

        var withoutFolder = await flatpak.ResolveFunctionAsync(flatpak.GetDefinition(), this.ContextFor(ToolCapableProvider()));
        var withFolder = await flatpakWithFolder.ResolveFunctionAsync(flatpakWithFolder.GetDefinition(), this.ContextFor(ToolCapableProvider()));

        using (Assert.EnterMultipleScope())
        {
            Assert.That(withoutFolder, Is.Null);
            Assert.That(withFolder?.DescriptionForLLM, Does.Contain("- Ablage ("), "The default folder counts while the settings name none.");
            Assert.That(flatpakWithFolder.GetSettingsWarnings(new Dictionary<string, string>()), Is.Empty);
            Assert.That(flatpak.GetSettingsWarnings(new Dictionary<string, string>()).Single(), Does.Contain("as a Flatpak, AI Studio may write only into folders you choose through the folder dialog"));
            Assert.That(flatpak.GetSettingsWarnings(new Dictionary<string, string> { [FileWritingSettings.WRITE_FOLDER_SETTING] = this.writeFolder }), Is.Empty);
        }
    }

    [Test]
    public async Task TheSettingsOfTheFilesToolsCountForWriting()
    {
        var chatFolder = Directory.CreateDirectory(Path.Combine(this.testRoot, "Projekte")).FullName;
        this.chat.Folders.Add(ChatFolders.ReadAndWrite(chatFolder));
        this.SettingsManager.ConfigurationData.Tools.Settings[FilesToolSettingsFields.OWNER_ID]["exclusions"] = "*geheim*";

        var outcome = await this.CallAsync(new() { ["path"] = "Projekte/Geheimnis.md", ["content"] = "a" }, ToolApprovalRequirement.ALWAYS);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(outcome.Content, Does.Contain(FileWritingErrorCodes.PATH_NOT_ALLOWED));
            Assert.That(Directory.GetFileSystemEntries(chatFolder), Is.Empty);
        }
    }

    [TestCase("0")]
    [TestCase("viele")]
    [TestCase("1001")]
    public async Task ALimitOutOfRangeKeepsTheToolFromRunning(string megabytes)
    {
        var tool = this.CreateTool();

        var state = await tool.ValidateConfigurationAsync(tool.GetDefinition(), new Dictionary<string, string> { [FileWritingSettings.MAX_FILE_MEGABYTES_SETTING] = megabytes });

        Assert.That(state?.IsConfigured, Is.False);
    }

    [Test]
    public void AnUnsetLimitIsTheDefault() => Assert.That(FileWritingSettings.Read(new Dictionary<string, string>()).MaxFileBytes, Is.EqualTo(50L * 1024 * 1024));

    private WriteFileTool CreateTool(DefaultWriteFolder? defaultWriteFolder = null) => new(this.CreateToolSettingsService(), defaultWriteFolder ?? new DefaultWriteFolder(null, LinuxPackageType.NOT_APPLICABLE), NullLogger<WriteFileTool>.Instance);

    private Task<ToolCallOutcome> CallAsync(JsonObject arguments, ToolApprovalRequirement confirmed)
    {
        var tool = this.CreateTool();
        return this.CreateToolExecutor().ExecuteAsync("call-1", ToolSelectionRules.WRITE_FILE_TOOL_ID, arguments.ToJsonString(), [(tool.GetDefinition(), tool)], new NoProvider(), this.chat, order: 1, confirmedRequirement: confirmed);
    }
}