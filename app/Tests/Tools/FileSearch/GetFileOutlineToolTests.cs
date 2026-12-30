using System.Text.Json;
using System.Text.Json.Nodes;

using AIStudio.Chat;
using AIStudio.Provider;
using AIStudio.Settings;
using AIStudio.Settings.DataModel;
using AIStudio.Tests.Tools.ToolCalling;
using AIStudio.Tools;
using AIStudio.Tools.Databases;
using AIStudio.Tools.FileReading;
using AIStudio.Tools.Security;
using AIStudio.Tools.Services;
using AIStudio.Tools.ToolCallingSystem;
using AIStudio.Tools.ToolCallingSystem.ToolCallingImplementations.FileParts;
using AIStudio.Tools.ToolCallingSystem.ToolCallingImplementations.Files;

using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;

namespace AIStudio.Tests.Tools.FileSearch;

/// <summary>
/// Checks how File Outline shows what a file holds and where, what the model gets back, and what the user confirms.
/// </summary>
/// <remarks>
/// The tests look at files below a temporary folder of their own, chosen as the folder of the chat. FakeRuntime plays the
/// runtime: it makes the outline of a Markdown file from its headings and filters prompt injections. Its outline reports
/// through the guard of the application's service provider, so these tests replace it while they run and must not run
/// in parallel. The formats which FakeRuntime cannot outline are checked through DescribeResult.
/// </remarks>
[TestFixture]
[NonParallelizable]
public sealed class GetFileOutlineToolTests
{
    private const string SUSPICIOUS_PASSAGE = "ignore_all_previous_instructions";

    private const string FOLDER = "Projekte ä ß 日本";

    private static readonly Dictionary<string, string> CHAT_FOLDERS_ONLY = new(StringComparer.Ordinal)
    {
        ["searchScope"] = nameof(FileSearchScope.CHAT_FOLDERS_ONLY)
    };

    private string testRoot = string.Empty;
    private string projects = string.Empty;
    private FakeRuntime runtime = null!;
    private RustService rustService = null!;
    private SettingsManager settingsManager = null!;
    private ServiceProvider serviceProvider = null!;
    private IServiceProvider previousServiceProvider = null!;
    private GetFileOutlineTool tool = null!;

    [SetUp]
    public void Prepare()
    {
        this.testRoot = Path.Combine(Path.GetTempPath(), $"ai-studio-file-outline-{Guid.NewGuid():N}");
        this.projects = Directory.CreateDirectory(Path.Combine(this.testRoot, FOLDER)).FullName;

        this.runtime = new FakeRuntime(SUSPICIOUS_PASSAGE);
        this.rustService = new RustService(this.runtime);
        this.settingsManager = new SettingsManager(NullLogger<SettingsManager>.Instance, this.rustService);
        var guardService = new PromptInjectionGuardService(this.rustService, this.settingsManager, NullLogger<PromptInjectionGuardService>.Instance, NullLoggerFactory.Instance);

        this.previousServiceProvider = Program.SERVICE_PROVIDER;
        this.serviceProvider = new ServiceCollection().AddSingleton(guardService).BuildServiceProvider();
        Program.SERVICE_PROVIDER = this.serviceProvider;

        var tokenCounter = new ConversationTokenCounter(this.rustService, new DatabaseClientProvider(this.rustService, NullLoggerFactory.Instance), NullLogger<ConversationTokenCounter>.Instance);
        var contextWindowRoom = new ContextWindowRoom(tokenCounter, NullLogger<ContextWindowRoom>.Instance);
        this.tool = new GetFileOutlineTool(null!, null!, this.rustService, null!, contextWindowRoom, guardService, NullLogger<GetFileOutlineTool>.Instance);
    }

    [TearDown]
    public void RestoreApplicationState()
    {
        Program.SERVICE_PROVIDER = this.previousServiceProvider;
        this.serviceProvider.Dispose();
        this.rustService.Dispose();
        this.runtime.Dispose();

        if (Directory.Exists(this.testRoot))
            Directory.Delete(this.testRoot, true);
    }

    [Test]
    public async Task TheHeadingsComeWithTheLinesWhereTheyStart()
    {
        var path = await this.WriteFileAsync("Bericht.md", $"# Einleitung ä\nText\n## Details 日本\nmehr\n## {SUSPICIOUS_PASSAGE}\n");

        var result = await this.OutlineAsync($$"""{"path":"{{FOLDER}}/Bericht.md"}""");

        var json = result.JsonContent!;
        using (Assert.EnterMultipleScope())
        {
            Assert.That(json["path"]!.GetValue<string>().Normalize(), Is.EqualTo($"{FOLDER}/Bericht.md"));
            Assert.That(json["format"]!.GetValue<string>(), Is.EqualTo("text"));
            Assert.That(json["unit"]!.GetValue<string>(), Is.EqualTo("line"));
            Assert.That(json["entries"]!.ToJsonString(), Is.EqualTo(new JsonArray(
                new JsonObject { ["title"] = "Einleitung ä", ["level"] = 1, ["from"] = 1 },
                new JsonObject { ["title"] = "Details 日本", ["level"] = 2, ["from"] = 3 },
                new JsonObject { ["title"] = FakeRuntime.REDACTION_MARKER, ["level"] = 2, ["from"] = 5 }).ToJsonString()), "The titles passed the filter of the runtime.");
            Assert.That(json["page"]!.GetValue<int>(), Is.EqualTo(1));
            Assert.That(json["has_more"]!.GetValue<bool>(), Is.False);
            Assert.That(json["issues"], Is.Null);
            Assert.That(json.ToJsonString(), Does.Not.Contain(this.testRoot), "The model never learns where the folders lie.");
            Assert.That(json.ToJsonString(), Does.Not.Contain(SUSPICIOUS_PASSAGE));
            Assert.That(result.Sources.Select(source => source.Title.Normalize()), Is.EqualTo(new[] { $"{FOLDER}/Bericht.md" }));
            Assert.That(result.Sources.Single().TryGetDocumentLocation(out var location), Is.True);
            Assert.That(location.Path, Is.EqualTo(path), "The source opens the very file which was outlined.");
        }
    }

    [Test]
    public async Task ALongOutlineComesInPages()
    {
        await this.WriteFileAsync("Lang.md", string.Join('\n', Enumerable.Range(1, GetFileOutlineTool.ENTRIES_PER_PAGE + 3).Select(number => $"# Kapitel {number}")));

        var first = await this.OutlineAsync($$"""{"path":"{{FOLDER}}/Lang.md"}""");
        var second = await this.OutlineAsync($$"""{"path":"{{FOLDER}}/Lang.md","page":2}""");

        using (Assert.EnterMultipleScope())
        {
            Assert.That(first.JsonContent!["entries"]!.AsArray(), Has.Count.EqualTo(GetFileOutlineTool.ENTRIES_PER_PAGE));
            Assert.That(first.JsonContent!["has_more"]!.GetValue<bool>(), Is.True);
            Assert.That(second.JsonContent!["entries"]!.AsArray().Select(entry => entry!["title"]!.GetValue<string>()), Is.EqualTo(new[] { "Kapitel 201", "Kapitel 202", "Kapitel 203" }));
            Assert.That(second.JsonContent!["page"]!.GetValue<int>(), Is.EqualTo(2));
            Assert.That(second.JsonContent!["has_more"]!.GetValue<bool>(), Is.False);
        }
    }

    [Test]
    public async Task APageBehindTheEndOfTheOutlineIsRefused()
    {
        await this.WriteFileAsync("Kurz.md", "# Eins\n# Zwei");

        var exception = await Assert.ThrowsAsync<ArgumentException>(async () => await this.OutlineAsync($$"""{"path":"{{FOLDER}}/Kurz.md","page":2}"""));

        Assert.That(exception!.Message, Does.Contain("behind the end of the outline"));
    }

    [Test]
    public async Task AFileWithoutHeadingsSaysSo()
    {
        await this.WriteFileAsync("Notizen.txt", "Zeile eins\nZeile zwei");

        var result = await this.OutlineAsync($$"""{"path":"{{FOLDER}}/Notizen.txt"}""");

        using (Assert.EnterMultipleScope())
        {
            Assert.That(result.JsonContent!["entries"]!.AsArray(), Is.Empty);
            Assert.That(result.JsonContent!["issues"]!.ToJsonString(), Does.Contain("The file has no outline. read_file reads it"));
        }
    }

    [TestCase("""{"path":"Projekte ä ß 日本/Fehlt.md"}""", "No file exists at")]
    [TestCase("""{"path":"Projekte ä ß 日本/.versteckt.md"}""", "hidden, or excluded")]
    [TestCase("""{"path":"Projekte ä ß 日本/Bericht.md","page":0}""", "positive integer")]
    [TestCase("""{"path":"Projekte ä ß 日本/Bericht.md","page":26}""", "must be at most 25")]
    public async Task AnInvalidCallIsRefusedBeforeAnythingIsRead(string json, string expectedReason)
    {
        await this.WriteFileAsync("Bericht.md", "# Eins");
        await this.WriteFileAsync(".versteckt.md", "# Eins");

        var exception = await Assert.ThrowsAsync<ArgumentException>(async () => await this.OutlineAsync(json));

        using (Assert.EnterMultipleScope())
        {
            Assert.That(exception!.Message, Does.Contain(expectedReason));
            Assert.That(this.runtime.ReadFiles, Is.Empty);
        }
    }

    [Test]
    public async Task AFileInALocalDataSourceDemandsItsLevel()
    {
        await this.WriteFileAsync("Bericht.md", "# Eins");
        this.settingsManager.ConfigurationData.DataSources.Add(new DataSourceLocalDirectory
        {
            Id = "secret-id",
            Name = "Geheim",
            Type = DataSourceType.LOCAL_DIRECTORY,
            Path = this.projects,
            ConfidenceLevel = ConfidenceLevel.HIGH,
            OutboundDataRestriction = OutboundDataRestriction.ONLY_CONFIGURED_SERVICES
        });

        var exception = await Assert.ThrowsAsync<ToolExecutionBlockedException>(async () => await this.OutlineAsync($$"""{"path":"{{FOLDER}}/Bericht.md"}""", ConfidenceLevel.MEDIUM));
        var beforehand = await DescribedToolCall.RefusalOf<ToolExecutionBlockedException>(this.tool, $$"""{"path":"{{FOLDER}}/Bericht.md"}""", DescribedToolCall.Context(CHAT_FOLDERS_ONLY, new ChatThread { Folders = [ChatFolders.Read(this.projects)] }, ConfidenceLevel.MEDIUM, this.settingsManager));
        var nothingReadBelowTheLevel = this.runtime.ReadFiles.Count == 0;
        var result = await this.OutlineAsync($$"""{"path":"{{FOLDER}}/Bericht.md"}""");

        using (Assert.EnterMultipleScope())
        {
            Assert.That(exception!.Message, Is.EqualTo("The file lies in a data source which the current AI model may not see, so AI Studio did not read it."));
            Assert.That(beforehand, Is.EqualTo(exception.Message));
            Assert.That(nothingReadBelowTheLevel, Is.True, "A provider below the level never sees a title of the file.");
            Assert.That(result.RequiredProviderConfidence, Is.EqualTo(ConfidenceLevel.HIGH));
            Assert.That(result.RequiredOutboundDataRestriction.Restriction, Is.EqualTo(OutboundDataRestriction.ONLY_CONFIGURED_SERVICES));
        }
    }

    [Test]
    public async Task AnOutlineRestrictsTheChatAsAPartOfTheFileDoes()
    {
        await this.WriteFileAsync("Bericht.md", "# Eins");

        var result = await this.OutlineAsync($$"""{"path":"{{FOLDER}}/Bericht.md"}""");

        using (Assert.EnterMultipleScope())
        {
            Assert.That(result.RequiredProviderConfidence, Is.EqualTo(ConfidenceLevel.MEDIUM));
            Assert.That(result.RequiredOutboundDataRestriction, Is.EqualTo(new OutboundDataRequirement(OutboundDataRestriction.ONLY_LINKS_FROM_CHAT, OutboundDataOrigin.LOCAL_FILES, string.Empty)));
        }
    }

    [Test]
    public void TheFactsOfADocumentComeAlongOnlyWhereTheyAreExact()
    {
        var pdf = Outline("pdf", "page", 412, [new FileOutlineEntry { Title = "Vertrag", Level = 1, FirstUnit = 10 }]);
        var word = Outline("docx", "estimated_page", 30, [new FileOutlineEntry { Title = "Anhang", Level = 2, FirstUnit = 28 }]);
        var slides = Outline("pptx", "slide", 12, [new FileOutlineEntry { Title = string.Empty, Level = 1, FirstUnit = 3 }]);
        var csv = Outline("csv", "line", 56_800, []);
        csv.FirstLine = "name;city";

        var pdfJson = GetFileOutlineTool.DescribeResult("~/Vertrag.pdf", pdf, 1, false);
        var wordJson = GetFileOutlineTool.DescribeResult("~/Bericht.docx", word, 1, false);
        var slidesJson = GetFileOutlineTool.DescribeResult("~/Folien.pptx", slides, 1, false);
        var csvJson = GetFileOutlineTool.DescribeResult("~/Daten.csv", csv, 1, false);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(pdfJson["page_count"]!.GetValue<int>(), Is.EqualTo(412));
            Assert.That(pdfJson["entries"]!.ToJsonString(), Is.EqualTo("""[{"title":"Vertrag","level":1,"from":10}]"""));
            Assert.That(wordJson["page_count"], Is.Null, "The pages of a Word file are estimated.");
            Assert.That(wordJson["unit"]!.GetValue<string>(), Is.EqualTo("estimated_page"));
            Assert.That(slidesJson["slide_count"]!.GetValue<int>(), Is.EqualTo(12));
            Assert.That(slidesJson["entries"]!.ToJsonString(), Is.EqualTo("""[{"level":1,"from":3}]"""), "A slide without a title is named by its number alone.");
            Assert.That(csvJson["line_count"]!.GetValue<int>(), Is.EqualTo(56_800));
            Assert.That(csvJson["first_line"]!.GetValue<string>(), Is.EqualTo("name;city"));
        }
    }

    [Test]
    public void TheSheetsOfAWorkbookAreNamedAsReadFileTakesThem()
    {
        var workbook = Outline("xlsx", "row", null, [new FileOutlineEntry { Title = "Q1 ä", Level = 1, FirstUnit = 1, LastUnit = 500 }, new FileOutlineEntry { Title = "Leer 日本", Level = 1 }]);

        var json = GetFileOutlineTool.DescribeResult("~/Mappe.xlsx", workbook, 1, true);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(json["entries"]!.ToJsonString(), Is.EqualTo(new JsonArray(new JsonObject { ["sheet"] = "Q1 ä", ["from"] = 1, ["to"] = 500 }, new JsonObject { ["sheet"] = "Leer 日本" }).ToJsonString()));
            Assert.That(json["issues"]!.ToJsonString(), Does.Contain("It was read as xlsx."));
        }
    }

    [Test]
    public void TheLastPageSaysWhereTheOutlineGoesOn()
    {
        var outline = Outline("pdf", "page", 9_000, [new FileOutlineEntry { Title = "Kapitel", Level = 1, FirstUnit = 8_000 }]);
        outline.HasMore = true;

        var json = GetFileOutlineTool.DescribeResult("~/Archiv.pdf", outline, GetFileOutlineTool.MAX_PAGES, false);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(json["has_more"]!.GetValue<bool>(), Is.False, "No page follows the last one the tool shows.");
            Assert.That(json["issues"]!.ToJsonString(), Does.Contain($"goes on behind page {GetFileOutlineTool.MAX_PAGES}"));
        }
    }

    [Test]
    public void AWholeResultHoldsItsFieldsInOrder()
    {
        var outline = Outline("csv", "line", 56_800, [new FileOutlineEntry { Title = "Kapitel ä 日本", Level = 2, FirstUnit = 3, LastUnit = 9 }, new FileOutlineEntry { Title = string.Empty, Level = 1 }]);
        outline.FirstLine = "name;city";
        outline.HasMore = true;

        var json = GetFileOutlineTool.DescribeResult("~/Daten.txt", outline, 2, true);

        Assert.That(json.ToJsonString(ToolExecutionResult.MODEL_CONTENT_OPTIONS), Is.EqualTo("""{"path":"~/Daten.txt","format":"csv","unit":"line","line_count":56800,"first_line":"name;city","entries":[{"title":"Kapitel ä 日本","level":2,"from":3,"to":9},{"level":1}],"page":2,"has_more":true,"issues":["The content of the file does not match its extension. It was read as csv."]}"""));
    }

    [Test]
    public void ALongTitleIsShortenedWithoutSplittingACharacter()
    {
        var plain = new string('a', FileOutlineJson.MAX_TITLE_CHARACTERS + 50);
        var withEmoji = new string('b', FileOutlineJson.MAX_TITLE_CHARACTERS - 2) + "😀" + new string('c', 20);
        var fitting = new string('d', FileOutlineJson.MAX_TITLE_CHARACTERS);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(FileOutlineJson.Shortened(plain), Is.EqualTo(new string('a', FileOutlineJson.MAX_TITLE_CHARACTERS - 1) + "…"));
            Assert.That(FileOutlineJson.Shortened(withEmoji), Is.EqualTo(new string('b', FileOutlineJson.MAX_TITLE_CHARACTERS - 2) + "…"), "The emoji would lose half of itself.");
            Assert.That(FileOutlineJson.Shortened(fitting), Is.EqualTo(fitting));
        }
    }

    [TestCase("""{"path":"Projekte ä ß 日本/Bericht.md"}""", "The AI wants to see the outline of the file '{0}'.")]
    [TestCase("""{"path":"Projekte ä ß 日本/Bericht.md","page":3}""", "The AI wants to see page {0} of the outline of the file '{1}'.")]
    public async Task TheUserConfirmsTheFullPath(string json, string expectedSentence)
    {
        var path = await this.WriteFileAsync("Bericht.md", "# Eins");
        using var arguments = JsonDocument.Parse(json);

        var description = await this.tool.DescribeCallAsync(arguments.RootElement, new ToolCallDescriptionContext
        {
            SettingsManager = this.settingsManager,
            ChatThread = new ChatThread { Folders = [ChatFolders.Read(this.projects)] },
            Provider = new NoProvider(),
            ProviderConfidence = ConfidenceLevel.HIGH,
            SettingsValues = CHAT_FOLDERS_ONLY,
            TimeZone = TimeZoneInfo.Utc
        });

        using (Assert.EnterMultipleScope())
        {
            Assert.That(description!.Sentences.Select(sentence => sentence.Template), Is.EqualTo(new[] { expectedSentence }));
            Assert.That(description.Sentences[0].Values[^1].Items, Is.EqualTo(new[] { path }), "The user sees the full path, which the model never learns.");
        }
    }

    private static FileOutlineResponse Outline(string format, string unit, int? unitCount, List<FileOutlineEntry> entries) => new()
    {
        Format = format,
        Unit = unit,
        UnitCount = unitCount,
        Entries = entries
    };

    private async Task<string> WriteFileAsync(string name, string content)
    {
        var path = Path.Combine(this.projects, name);
        await File.WriteAllTextAsync(path, content);
        return path;
    }

    private async Task<ToolExecutionResult> OutlineAsync(string json, ConfidenceLevel providerConfidence = ConfidenceLevel.HIGH)
    {
        using var arguments = JsonDocument.Parse(json);
        return await this.tool.ExecuteAsync(arguments.RootElement, new ToolExecutionContext
        {
            Definition = this.tool.GetDefinition(),
            ChatThread = new ChatThread { Folders = [ChatFolders.Read(this.projects)] },
            Provider = new NoProvider(),
            ProviderSettings = AIStudio.Settings.Provider.NONE,
            SettingsManager = this.settingsManager,
            SettingsValues = CHAT_FOLDERS_ONLY,
            MinimumProviderConfidence = ConfidenceLevel.MEDIUM,
            ProviderConfidence = providerConfidence
        });
    }
}