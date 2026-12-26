using System.IO.Compression;
using System.Text.Json.Nodes;

using AIStudio.Chat;
using AIStudio.Provider;
using AIStudio.Tests.Tools.ToolCalling;
using AIStudio.Tools;
using AIStudio.Tools.FileWriting;
using AIStudio.Tools.Rust;
using AIStudio.Tools.Services;
using AIStudio.Tools.ToolCallingSystem;
using AIStudio.Tools.ToolCallingSystem.ToolCallingImplementations.Files;
using AIStudio.Tools.ToolCallingSystem.ToolCallingImplementations.FileWriting;

using DocumentFormat.OpenXml;
using DocumentFormat.OpenXml.Packaging;
using DocumentFormat.OpenXml.Validation;

using Microsoft.Extensions.Logging.Abstractions;

using W = DocumentFormat.OpenXml.Wordprocessing;

namespace AIStudio.Tests.Tools.FileWriting;

/// <summary>
/// Checks whole calls of Create Document without a template, as the tool executor runs them with the settings of the user.
/// </summary>
/// <remarks>
/// Pandoc writes such a document, so the tests which need one are left out on a computer without it, such as the servers
/// of the pipeline. Everything else is refused before Pandoc runs, and holds on every computer.
/// </remarks>
[TestFixture]
[NonParallelizable]
public sealed class CreateDocumentToolTests : ToolRegistryTestBase
{
    private const string NAME = "Bericht ä ß € é ø ş ł ж 日本 한";
    private const string SENTENCE = "Größe: 5 €, ø ş ł ж 日本 한, a\u0308.";
    private const string MARKDOWN = $"# Übersicht\n\n{SENTENCE}\n\n| Ort | Zahl |\n|---|---|\n| Łódź | 3 |\n\nMit $x^2$ dazu.";

    private string testRoot = string.Empty;
    private string writeFolder = string.Empty;
    private ChatThread chat = null!;
    private KnownFileContents known = null!;
    private RustService pandocService = null!;

    [SetUp]
    public void CreateTestRoot()
    {
        this.testRoot = Directory.CreateTempSubdirectory("ai-studio-create-document-").FullName;
        this.writeFolder = Path.Combine(this.testRoot, "Ablage");
        this.chat = new ChatThread();
        this.known = new KnownFileContents();
        this.pandocService = new RustService(new PandocTestRuntime());
        this.SettingsManager.ConfigurationData.Tools.Settings[FilesToolSettingsFields.OWNER_ID] = new(StringComparer.Ordinal)
        {
            ["searchScope"] = nameof(FileSearchScope.CHAT_FOLDERS_ONLY),
            [FileWritingSettings.WRITE_FOLDER_SETTING] = this.writeFolder,
        };
    }

    [TearDown]
    public void DeleteTestRoot()
    {
        this.pandocService.Dispose();
        Directory.Delete(this.testRoot, true);
    }

    [Test]
    public async Task AWordDocumentHoldsTheTextAndTheNoticeThatAIGeneratedIt()
    {
        await this.IgnoreWithoutPandocAsync();
        this.SettingsManager.ConfigurationData.App.AddAIGeneratedContentDisclosure = true;

        var outcome = await this.CallAsync($"Ablage/2026/{NAME}.docx", MARKDOWN);

        var path = Path.Combine(this.writeFolder, "2026", $"{NAME}.docx");
        Assert.That(outcome.Trace.Status, Is.EqualTo(ToolInvocationTraceStatus.SUCCESS), outcome.Content);
        using var document = WordprocessingDocument.Open(path, false);
        var body = document.MainDocumentPart!.Document!.Body!;
        var paragraphs = body.Descendants<W.Paragraph>().Select(paragraph => paragraph.InnerText.Normalize()).ToList();
        using (Assert.EnterMultipleScope())
        {
            Assert.That(paragraphs, Is.SupersetOf(new[] { "Übersicht", SENTENCE.Normalize(), "Łódź" }), "Pandoc may compose a decomposed letter, but none gets lost.");
            Assert.That(paragraphs[^1], Is.EqualTo("This content was generated using artificial intelligence (AI)."));
            Assert.That(body.Descendants<DocumentFormat.OpenXml.Math.OfficeMath>().Count(), Is.EqualTo(1), "The formula is one of Word, not LaTeX.");
            Assert.That(new OpenXmlValidator(FileFormatVersions.Office2019).Validate(document).Select(error => error.Description), Is.Empty);
        }
    }

    [Test]
    public async Task TheModelLearnsWhatWasWrittenButNothingRepeatsTheText()
    {
        await this.IgnoreWithoutPandocAsync();

        var outcome = await this.CallAsync($"Ablage/{NAME}.odt", MARKDOWN);

        var path = Path.Combine(this.writeFolder, $"{NAME}.odt");
        Assert.That(outcome.Trace.Status, Is.EqualTo(ToolInvocationTraceStatus.SUCCESS), outcome.Content);
        await using var archive = await ZipFile.OpenReadAsync(path);
        using var reader = new StreamReader(await archive.GetEntry("content.xml")!.OpenAsync());
        var content = await reader.ReadToEndAsync();
        var tracedArguments = JsonNode.Parse(outcome.Trace.ArgumentsJson)!;
        var expectedResult = new JsonObject { ["path"] = $"Ablage/{NAME}.odt", ["action"] = "created", ["bytes"] = new FileInfo(path).Length, ["format"] = "odt" };
        using (Assert.EnterMultipleScope())
        {
            Assert.That(content, Does.Contain("Übersicht").And.Contain("Łódź"));
            Assert.That(JsonNode.DeepEquals(JsonNode.Parse(outcome.Content), expectedResult), Is.True, outcome.Content);
            Assert.That(outcome.Trace.WrittenFiles.Single().Path, Is.EqualTo(path));
            Assert.That((string?)tracedArguments["path"], Is.EqualTo($"Ablage/{NAME}.odt"));
            Assert.That((string?)tracedArguments["content"], Does.StartWith($"{MARKDOWN.Length} characters"));
            Assert.That(Directory.GetFileSystemEntries(this.writeFolder), Has.Length.EqualTo(1), "No temporary file stays behind.");
        }
    }

    [Test]
    public async Task ADocumentWhichAppearsAfterTheConfirmationStaysAsItIs()
    {
        await this.IgnoreWithoutPandocAsync();
        await this.WriteExistingAsync("Alt.docx");
        this.known.AddReadFile(Path.Combine(this.writeFolder, "Alt.docx"));

        var outcome = await this.CallAsync("Ablage/Alt.docx", MARKDOWN, FileWritingToolCalls.OVERWRITE);
        var untouchedText = await File.ReadAllTextAsync(Path.Combine(this.writeFolder, "Alt.docx"));
        var confirmedOutcome = await this.CallAsync("Ablage/Alt.docx", MARKDOWN, FileWritingToolCalls.OVERWRITE, ToolApprovalRequirement.EVERY_CALL);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(CodeOf(outcome), Is.EqualTo(FileWritingErrorCodes.NOT_CONFIRMED), "The user confirmed a new file.");
            Assert.That(untouchedText, Is.EqualTo("alt"));
            Assert.That(confirmedOutcome.Content, Does.Contain("overwritten"));
        }
    }

    [Test]
    public async Task WithoutPandocTheModelLearnsSoAndNothingIsWritten([Values(".docx", ".odt")] string extension)
    {
        using var service = new RustService(PandocTestRuntime.WithoutPandoc(this.testRoot));

        var outcome = await this.CallAsync($"Ablage/{NAME}{extension}", MARKDOWN, rustService: service);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(CodeOf(outcome), Is.EqualTo(FileWritingErrorCodes.PANDOC_MISSING));
            Assert.That(outcome.Trace.StatusMessage, Does.Contain($"'Ablage/{NAME}{extension}'").And.Contain("Pandoc can be installed on the page 'Information'"), "The user reads it below the answer.");
            Assert.That(outcome.Trace.WrittenFiles, Is.Empty);
            Assert.That(Directory.Exists(this.writeFolder), Is.False);
        }
    }

    [TestCase("Bericht.pdf")]
    [TestCase("Bericht.doc")]
    [TestCase("Bericht.dotx")]
    [TestCase("Bericht.tex")]
    [TestCase("Bericht")]
    public async Task AnyOtherTypeOfFileIsRefused(string fileName)
    {
        var outcome = await this.CallAsync($"Ablage/{fileName}", MARKDOWN);
        var beforehand = await DescribedToolCall.RefusalOf<ToolExecutionBlockedException>(this.CreateTool(), ArgumentsOf($"Ablage/{fileName}", MARKDOWN), DescribedToolCall.Context(chatThread: this.chat, knownFileContents: this.known));

        using (Assert.EnterMultipleScope())
        {
            Assert.That(CodeOf(outcome), Is.EqualTo(FileWritingErrorCodes.UNSUPPORTED_FORMAT));
            Assert.That(outcome.Content, Does.Contain($"'Ablage/{fileName}'").And.Contain(".docx").And.Contain(".odt"));
            Assert.That(beforehand, Is.EqualTo(MessageOf(outcome)), "No other folder helps, so nobody is asked.");
        }
    }

    [Test]
    public async Task ALinkToAFileOfAnotherTypeIsRefused()
    {
        if (OperatingSystem.IsWindows())
        {
            Assert.Ignore("On Windows, creating a link needs rights which a test run may lack.");
            return;
        }

        await this.WriteExistingAsync("Notizen.txt");
        File.CreateSymbolicLink(Path.Combine(this.writeFolder, "Bericht.docx"), Path.Combine(this.writeFolder, "Notizen.txt"));

        var outcome = await this.CallAsync("Ablage/Bericht.docx", MARKDOWN, FileWritingToolCalls.OVERWRITE, ToolApprovalRequirement.EVERY_CALL);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(CodeOf(outcome), Is.EqualTo(FileWritingErrorCodes.UNSUPPORTED_FORMAT));
            Assert.That(await File.ReadAllTextAsync(Path.Combine(this.writeFolder, "Notizen.txt")), Is.EqualTo("alt"));
        }
    }

    [Test]
    public async Task AnExistingFileIsRefusedBeforeTheDocumentComesAbout()
    {
        await this.WriteExistingAsync("Alt.docx");
        using var service = new RustService(PandocTestRuntime.WithoutPandoc(this.testRoot));

        var outcome = await this.CallAsync("Ablage/Alt.docx", MARKDOWN, rustService: service);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(CodeOf(outcome), Is.EqualTo(FileWritingErrorCodes.EXISTS), "Otherwise, the missing Pandoc would show first.");
            Assert.That(outcome.Content, Does.Contain("'Ablage/Alt (2).docx'"));
        }
    }

    [Test]
    public async Task ADocumentTheAIHasNotReadStaysAsItIs()
    {
        await this.WriteExistingAsync("Alt.docx");
        using var service = new RustService(PandocTestRuntime.WithoutPandoc(this.testRoot));

        var beforehand = await DescribedToolCall.RefusalBeforehandAndInTheRun<ToolExecutionBlockedException>(this.CreateTool(), ArgumentsOf("Ablage/Alt.docx", MARKDOWN, FileWritingToolCalls.OVERWRITE), DescribedToolCall.Context(chatThread: this.chat, knownFileContents: this.known));
        var outcome = await this.CallAsync("Ablage/Alt.docx", MARKDOWN, FileWritingToolCalls.OVERWRITE, ToolApprovalRequirement.EVERY_CALL, service);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(beforehand, Does.StartWith("The AI has not read the file 'Ablage/Alt.docx' as it is now"));
            Assert.That(CodeOf(outcome), Is.EqualTo(FileWritingErrorCodes.NOT_READ), "Otherwise, the missing Pandoc would show first.");
            Assert.That(await File.ReadAllTextAsync(Path.Combine(this.writeFolder, "Alt.docx")), Is.EqualTo("alt"));
        }
    }

    [TestCase("")]
    [TestCase(" \n\t")]
    public async Task ADocumentWithoutAnyTextIsRefused(string content) => Assert.That((await this.CallAsync("Ablage/Leer.docx", content)).Content, Does.Contain("Argument 'content' is empty"));

    [Test]
    public async Task ADocumentCannotBeAppendedTo() => Assert.That((await this.CallAsync("Ablage/Alt.docx", MARKDOWN, "append")).Content, Does.Contain("one of refuse, overwrite"));

    [Test]
    public async Task TheConfirmationNamesTheFileButNoSizeItWouldHaveToGuess()
    {
        await this.WriteExistingAsync("Alt.docx");
        this.known.AddReadFile(Path.Combine(this.writeFolder, "Alt.docx"));
        var folder = Path.Combine(this.writeFolder, "Neu");

        using (Assert.EnterMultipleScope())
        {
            Assert.That(await this.DescribeAsync("Ablage/Neu/Bericht.docx"), Is.EqualTo($"The AI wants to create the file '[{Path.Combine(folder, "Bericht.docx")}]'. The folder '[{folder}]' does not exist yet, so it will be created."));
            Assert.That(await this.DescribeAsync("Ablage/Alt.docx", FileWritingToolCalls.OVERWRITE), Does.StartWith($"The AI wants to overwrite the file '[{Path.Combine(this.writeFolder, "Alt.docx")}]'. The file takes [").And.EndWith("] now. Its previous content cannot be restored."));
            Assert.That(await DescribedToolCall.RefusalOf<ToolExecutionBlockedException>(this.CreateTool(), ArgumentsOf("Ablage/Alt.docx", MARKDOWN), DescribedToolCall.Context(chatThread: this.chat, knownFileContents: this.known)), Does.Contain("'Ablage/Alt (2).docx'"), "The model learns a free name without anybody being asked.");
        }
    }

    [Test]
    public async Task ReplacingADocumentAsksEachTime()
    {
        await this.WriteExistingAsync("Alt.docx");
        this.known.AddReadFile(Path.Combine(this.writeFolder, "Alt.docx"));
        var tool = this.CreateTool();
        var context = DescribedToolCall.Context(chatThread: this.chat, knownFileContents: this.known);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(await tool.GetCallApprovalRequirementAsync(DescribedToolCall.Arguments(ArgumentsOf("Ablage/Neu.docx", MARKDOWN)), context), Is.EqualTo(ToolApprovalRequirement.ALWAYS));
            Assert.That(await tool.GetCallApprovalRequirementAsync(DescribedToolCall.Arguments(ArgumentsOf("Ablage/Alt.docx", MARKDOWN, FileWritingToolCalls.OVERWRITE)), context), Is.EqualTo(ToolApprovalRequirement.EVERY_CALL));
        }
    }

    private static string? CodeOf(ToolCallOutcome outcome) => (string?)JsonNode.Parse(outcome.Content)?["error"]?["code"];

    private static string? MessageOf(ToolCallOutcome outcome) => (string?)JsonNode.Parse(outcome.Content)?["error"]?["message"];

    private static string ArgumentsOf(string path, string content, string? ifExists = null)
    {
        var arguments = new JsonObject { ["path"] = path, ["content"] = content };
        if (ifExists is not null)
            arguments["if_exists"] = ifExists;

        return arguments.ToJsonString();
    }

    private async Task IgnoreWithoutPandocAsync()
    {
        if (!(await Pandoc.CheckAvailabilityAsync(this.pandocService, showMessages: false, showSuccessMessage: false)).IsAvailable)
            Assert.Ignore("This computer has no Pandoc, or one which is too old.");
    }

    private async Task WriteExistingAsync(string fileName)
    {
        Directory.CreateDirectory(this.writeFolder);
        await File.WriteAllTextAsync(Path.Combine(this.writeFolder, fileName), "alt");
    }

    private CreateDocumentTool CreateTool(RustService? rustService = null) => new(this.SettingsManager, this.CreateToolSettingsService(), new DefaultWriteFolder(null, LinuxPackageType.NOT_APPLICABLE), new AIGeneratedContentDisclosureService(this.SettingsManager), null!, null!, rustService ?? this.pandocService, NullLogger<CreateDocumentTool>.Instance);

    private async Task<string> DescribeAsync(string path, string? ifExists = null) => DescribedToolCall.Show(await this.CreateTool().DescribeCallAsync(DescribedToolCall.Arguments(ArgumentsOf(path, MARKDOWN, ifExists)), DescribedToolCall.Context(chatThread: this.chat, knownFileContents: this.known)));

    private Task<ToolCallOutcome> CallAsync(string path, string content, string? ifExists = null, ToolApprovalRequirement confirmed = ToolApprovalRequirement.ALWAYS, RustService? rustService = null)
    {
        var tool = this.CreateTool(rustService);
        return this.CreateToolExecutor().ExecuteAsync("call-1", ToolSelectionRules.CREATE_DOCUMENT_TOOL_ID, ArgumentsOf(path, content, ifExists), [(tool.GetDefinition(), tool)], new NoProvider(), this.chat, order: 1, confirmedRequirement: confirmed, knownFileContents: this.known);
    }
}