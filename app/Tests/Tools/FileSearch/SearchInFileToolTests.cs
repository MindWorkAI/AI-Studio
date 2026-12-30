using System.Collections.Specialized;
using System.Globalization;
using System.Net;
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
using AIStudio.Tools.RAG;
using AIStudio.Tools.Security;
using AIStudio.Tools.Services;
using AIStudio.Tools.ToolCallingSystem;
using AIStudio.Tools.ToolCallingSystem.ToolCallingImplementations.FileParts;
using AIStudio.Tools.ToolCallingSystem.ToolCallingImplementations.Files;

using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;

namespace AIStudio.Tests.Tools.FileSearch;

/// <summary>
/// Checks what Search In File asks the runtime, where its calls go on, what the model gets back, and what the user
/// confirms.
/// </summary>
/// <remarks>
/// The tests search files below a temporary folder of their own, chosen as the folder of the chat. FakeRuntime plays the
/// runtime and answers each search as the test prepared it, in the wire format of the runtime: how the runtime finds the
/// phrases, builds the excerpts, and filters them, its own tests check, see runtime/src/file_data/search.rs. It counts
/// four characters as a token. The guard of the application's service provider is replaced while the tests run, so they
/// must not run in parallel.
/// </remarks>
[TestFixture]
[NonParallelizable]
public sealed class SearchInFileToolTests
{
    private const string SUSPICIOUS_PASSAGE = "ignore_all_previous_instructions";

    private const string FOLDER = "Projekte ä ß 日本";

    private static readonly Model CHAT_MODEL = new("model-of-a-test", "Model of a test");

    private static readonly Dictionary<string, string> CHAT_FOLDERS_ONLY = new(StringComparer.Ordinal)
    {
        ["searchScope"] = nameof(FileSearchScope.CHAT_FOLDERS_ONLY)
    };

    private string testRoot = string.Empty;
    private string projects = string.Empty;
    private FakeRuntime runtime = null!;
    private RustService rustService = null!;
    private SettingsManager settingsManager = null!;
    private ContextWindowRoom contextWindowRoom = null!;
    private PromptInjectionGuardService guardService = null!;
    private ServiceProvider serviceProvider = null!;
    private IServiceProvider previousServiceProvider = null!;

    [SetUp]
    public void Prepare()
    {
        this.testRoot = Path.Combine(Path.GetTempPath(), $"ai-studio-search-in-file-{Guid.NewGuid():N}");
        this.projects = Directory.CreateDirectory(Path.Combine(this.testRoot, FOLDER)).FullName;

        this.runtime = new FakeRuntime(SUSPICIOUS_PASSAGE);
        this.rustService = new RustService(this.runtime);
        this.settingsManager = new SettingsManager(NullLogger<SettingsManager>.Instance, this.rustService);
        this.guardService = new PromptInjectionGuardService(this.rustService, this.settingsManager, NullLogger<PromptInjectionGuardService>.Instance, NullLoggerFactory.Instance);

        this.previousServiceProvider = Program.SERVICE_PROVIDER;
        this.serviceProvider = new ServiceCollection().AddSingleton(this.guardService).BuildServiceProvider();
        Program.SERVICE_PROVIDER = this.serviceProvider;

        var tokenCounter = new ConversationTokenCounter(this.rustService, new DatabaseClientProvider(this.rustService, NullLoggerFactory.Instance), NullLogger<ConversationTokenCounter>.Instance);
        this.contextWindowRoom = new ContextWindowRoom(tokenCounter, NullLogger<ContextWindowRoom>.Instance);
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
    public async Task EachHitNamesItsLineAndShowsItsExcerpt()
    {
        var path = await this.WriteFileAsync("Vertrag.txt", "Präambel");
        this.runtime.AnswerNextSearch(Found("text", "line", new JsonArray(Hit(2, 0, 13, "Die KÜNDIGUNG erfolgt schriftlich.", [0]), Hit(4, 0, 18, "Nach der Ku\u0308ndigung endet alles 日本.", [0])), new JsonArray(Searched(1, 4))));

        var result = await this.SearchAsync($$"""{"path":"{{FOLDER}}/Vertrag.txt","phrases":["Kündigung"]}""");

        var json = result.JsonContent!;
        var query = this.runtime.RequestedSearches.Single();
        using (Assert.EnterMultipleScope())
        {
            Assert.That(query["path"], Is.EqualTo(path));
            Assert.That(PhrasesOf(query), Is.EqualTo(new[] { "Kündigung" }));
            Assert.That(query["max_hits"], Is.EqualTo("20"), "The runtime returns one hit more, which tells where the next call goes on.");
            Assert.That(query["max_milliseconds"], Is.EqualTo("60000"), "The runtime holds the time of the search itself.");
            Assert.That(new[] { query["from"], query["to"], query["sheet"], query["skip_characters"] }, Is.All.Null);
            Assert.That(json["path"]!.GetValue<string>().Normalize(), Is.EqualTo($"{FOLDER}/Vertrag.txt"));
            Assert.That(json["unit"]!.GetValue<string>(), Is.EqualTo("line"));
            Assert.That(json["searched"]!.ToJsonString(), Is.EqualTo("""[{"from":1,"to":4}]"""));
            Assert.That(json["hits"]!.ToJsonString(), Is.EqualTo(new JsonArray(
                new JsonObject { ["line"] = 2, ["excerpt"] = "Die KÜNDIGUNG erfolgt schriftlich." },
                new JsonObject { ["line"] = 4, ["excerpt"] = "Nach der Ku\u0308ndigung endet alles 日本." }).ToJsonString()), "The excerpts come as the runtime filtered them.");

            Assert.That(json["has_more"]!.GetValue<bool>(), Is.False);
            Assert.That(json["next"], Is.Null);
            Assert.That(json["issues"], Is.Null);
            Assert.That(json.ToJsonString(), Does.Not.Contain(this.testRoot), "The model never learns where the folders lie.");
            Assert.That(result.Sources.Select(source => source.Title.Normalize()), Is.EqualTo(new[] { $"{FOLDER}/Vertrag.txt" }), "One file is one source; the passages name the lines of the hits.");
            Assert.That(result.Sources[0].TryGetDocumentLocation(out var location), Is.True);
            Assert.That(location.Path, Is.EqualTo(path), "The source opens the very file which was searched.");
            Assert.That(result.Passages.Select(passage => passage.StartLine), Is.EqualTo(new int?[] { 2, 4 }), "Each hit is a passage of its own.");
            Assert.That(result.Passages.Select(passage => passage.Text), Is.EqualTo(ExcerptsOf(result)), "The user reads below the answer exactly the excerpts the AI got.");
            Assert.That(result.Passages.Select(passage => passage.Path), Is.All.EqualTo(path));
            Assert.That(result.Passages.GetPassagesOf(result.Sources[0]), Has.Count.EqualTo(2), "The passages are found under the source of their file.");
        }
    }

    [Test]
    public async Task WithSeveralPhrasesEachHitNamesThoseItHolds()
    {
        await this.WriteFileAsync("Vertrag.txt", "Laufzeit");
        this.runtime.AnswerNextSearch(Found("text", "line", new JsonArray(Hit(1, 0, 22, "Laufzeit und Kündigung", [0, 1]), Hit(2, 0, 16, "nur die Laufzeit", [1])), new JsonArray(Searched(1, 3))));

        var result = await this.SearchAsync($$"""{"path":"{{FOLDER}}/Vertrag.txt","phrases":["Kündigung","Laufzeit"]}""");

        using (Assert.EnterMultipleScope())
        {
            Assert.That(PhrasesOf(this.runtime.RequestedSearches.Single()), Is.EqualTo(new[] { "Kündigung", "Laufzeit" }));
            Assert.That(result.JsonContent!["hits"]!.ToJsonString(), Is.EqualTo(new JsonArray(
                new JsonObject { ["line"] = 1, ["excerpt"] = "Laufzeit und Kündigung", ["phrases"] = new JsonArray("Kündigung", "Laufzeit") },
                new JsonObject { ["line"] = 2, ["excerpt"] = "nur die Laufzeit", ["phrases"] = new JsonArray("Laufzeit") }).ToJsonString()));
        }
    }

    [Test]
    public async Task AFullCallNamesWhereTheNextOneGoesOn()
    {
        await this.WriteFileAsync("Liste.txt", "Treffer");
        this.runtime.AnswerNextSearch(Found("text", "line", HitsOnLines(1, 21), new JsonArray(Searched(1, 21))));
        this.runtime.AnswerNextSearch(Found("text", "line", HitsOnLines(21, 5), new JsonArray(Searched(21, 25))));

        var first = await this.SearchAsync($$"""{"path":"{{FOLDER}}/Liste.txt","phrases":["treffer"]}""");
        var second = await this.SearchAsync(first.JsonContent!["next"]!.ToJsonString());

        using (Assert.EnterMultipleScope())
        {
            Assert.That(LinesOf(first), Is.EqualTo(Enumerable.Range(1, FilePhraseSearcher.MAX_HITS)), "The 21st hit only tells where the next call goes on.");
            Assert.That(first.JsonContent!["searched"]!.ToJsonString(), Is.EqualTo("""[{"from":1,"to":20}]"""), "Line 21 is where the next call starts.");
            Assert.That(first.JsonContent!["has_more"]!.GetValue<bool>(), Is.True);
            Assert.That(NextOf(first), Is.EqualTo(new Dictionary<string, string> { ["path"] = $"{FOLDER}/Liste.txt", ["phrases"] = """["treffer"]""", ["from"] = "21" }));
            Assert.That(this.runtime.RequestedSearches[1]["from"], Is.EqualTo("21"), "The next call goes on where the first stopped, not from the start of the file.");
            Assert.That(this.runtime.RequestedSearches[1]["skip_characters"], Is.Null);
            Assert.That(LinesOf(second), Is.EqualTo(Enumerable.Range(21, 5)));
            Assert.That(second.JsonContent!["has_more"]!.GetValue<bool>(), Is.False);
        }
    }

    [Test]
    public async Task AUnitWithManyHitsGoesOnInsideIt()
    {
        await this.WriteFileAsync("Eine Zeile.txt", "Treffer");
        var hits = new JsonArray([..Enumerable.Range(0, 21).Select(index => (JsonNode)Hit(1, index * 411, index * 411 + 9, $"…Treffer{index + 1:D2} xxx…", [0]))]);
        this.runtime.AnswerNextSearch(Found("text", "line", hits, new JsonArray(Searched(1, 1))));
        this.runtime.AnswerNextSearch(Found("text", "line", new JsonArray(Hit(1, 8_220, 8_229, "…Treffer21 xxx…", [0])), new JsonArray(Searched(1, 1))));

        var first = await this.SearchAsync($$"""{"path":"{{FOLDER}}/Eine Zeile.txt","phrases":["Treffer"]}""");
        var second = await this.SearchAsync(first.JsonContent!["next"]!.ToJsonString());

        using (Assert.EnterMultipleScope())
        {
            Assert.That(ExcerptsOf(first), Has.Count.EqualTo(FilePhraseSearcher.MAX_HITS));
            Assert.That(ExcerptsOf(first)[^1], Does.Contain("Treffer20"));
            Assert.That(first.JsonContent!["searched"]!.ToJsonString(), Is.EqualTo("""[{"from":1,"to":1}]"""), "The next call goes on inside line 1, which this one searched in part.");
            Assert.That(NextOf(first), Is.EqualTo(new Dictionary<string, string> { ["path"] = $"{FOLDER}/Eine Zeile.txt", ["phrases"] = """["Treffer"]""", ["from"] = "1", ["skip_characters"] = "8220" }), "The next call starts in front of the 21st hit.");
            Assert.That(this.runtime.RequestedSearches[1]["skip_characters"], Is.EqualTo("8220"));
            Assert.That(ExcerptsOf(second), Is.EqualTo(new[] { "…Treffer21 xxx…" }));
        }
    }

    /// <remarks>
    /// Many transcripts and JSON files are a single line. A hit which only named line 1 would lead read_file to the start
    /// of the file.
    /// </remarks>
    [Test]
    public void AHitFarInsideALongLineNamesTheCharactersInFrontOfIt()
    {
        var facts = new FileFacts("text", FileReadUnit.LINE, null, []);
        const int NEAR = FilePartJson.FAR_INSIDE_UNIT_CHARACTERS;
        var hits = new[] { new FilePhraseHit(1, null, NEAR, NEAR + 9, "…nahe…", [0], NEAR), new FilePhraseHit(1, null, 48_213, 48_222, "…weit…", [0], 48_213) };

        var json = SearchInFileTool.DescribeResult("~/Interview ä 日本.txt", facts, ["Kündigung"], [new FilePartRange(null, 1, 1)], hits, null, []);

        Assert.That(json["hits"]!.ToJsonString(), Is.EqualTo(new JsonArray(
            new JsonObject { ["line"] = 1, ["excerpt"] = "…nahe…" },
            new JsonObject { ["line"] = 1, ["skip_characters"] = 48_213, ["excerpt"] = "…weit…" }).ToJsonString()));
    }

    [Test]
    public async Task ACallWhichRanOutOfTimeGoesOnWhereTheRuntimeStopped()
    {
        await this.WriteFileAsync("Lang.txt", "Laufzeit");
        var resume = new JsonObject { ["from"] = 1, ["sheet"] = null, ["skip_characters"] = 409 };
        this.runtime.AnswerNextSearch(Found("text", "line", new JsonArray(Hit(1, 251, 409, "…aaa Laufzeit bbb…", [0])), new JsonArray(Searched(1, 1)), resume: resume));

        var result = await this.SearchAsync($$"""{"path":"{{FOLDER}}/Lang.txt","phrases":["Laufzeit","Kündigung"]}""");

        using (Assert.EnterMultipleScope())
        {
            Assert.That(ExcerptsOf(result), Is.EqualTo(new[] { "…aaa Laufzeit bbb…" }));
            Assert.That(result.JsonContent!["issues"]!.ToJsonString(), Does.Contain("stopped before the end of the file to answer in time"));
            Assert.That(result.JsonContent!["has_more"]!.GetValue<bool>(), Is.True);
            Assert.That(NextOf(result), Is.EqualTo(new Dictionary<string, string> { ["path"] = $"{FOLDER}/Lang.txt", ["phrases"] = new JsonArray("Laufzeit", "Kündigung").ToJsonString(), ["from"] = "1", ["skip_characters"] = "409" }), "The next call goes on where the runtime stopped.");
        }
    }

    [Test]
    public async Task PagesTellTheirCountAndARangeEndsTheCall()
    {
        await this.WriteFileAsync("Notizbuch.one", "ONE");
        this.runtime.AnswerNextSearch(Found("onenote", "page", new JsonArray(Hit(3, 0, 20, "Seite drei Kündigung", [0])), new JsonArray(Searched(2, 3)), unitCount: 4, moreFollows: true));

        var result = await this.SearchAsync($$"""{"path":"{{FOLDER}}/Notizbuch.one","phrases":["Kündigung"],"from":2,"to":3}""");

        var json = result.JsonContent!;
        var query = this.runtime.RequestedSearches.Single();
        using (Assert.EnterMultipleScope())
        {
            Assert.That(new[] { query["from"], query["to"] }, Is.EqualTo(new[] { "2", "3" }));
            Assert.That(json["unit"]!.GetValue<string>(), Is.EqualTo("page"));
            Assert.That(json["page_count"]!.GetValue<int>(), Is.EqualTo(4));
            Assert.That(json["searched"]!.ToJsonString(), Is.EqualTo("""[{"from":2,"to":3}]"""));
            Assert.That(json["hits"]!.ToJsonString(), Is.EqualTo(new JsonArray(new JsonObject { ["page"] = 3, ["excerpt"] = "Seite drei Kündigung" }).ToJsonString()));
            Assert.That(json["has_more"]!.GetValue<bool>(), Is.True, "The file goes on behind the range.");
            Assert.That(NextOf(result), Is.EqualTo(new Dictionary<string, string> { ["path"] = $"{FOLDER}/Notizbuch.one", ["phrases"] = new JsonArray("Kündigung").ToJsonString(), ["from"] = "4" }));
            Assert.That(result.Sources.Single().Title.Normalize(), Is.EqualTo($"{FOLDER}/Notizbuch.one"));
            Assert.That(result.Passages.Select(passage => passage.PageNumber), Is.EqualTo(new int?[] { 3 }));
            Assert.That(result.Passages.Select(passage => passage.Text), Is.EqualTo(new[] { "Seite drei Kündigung" }));
        }
    }

    [Test]
    public async Task AWorkbookIsSearchedSheetBySheet()
    {
        await this.WriteFileAsync("Mappe.xlsx", "XLSX");
        string[] sheets = ["Q1 ä", "Q2 日本"];
        this.runtime.AnswerNextSearch(Found("xlsx", "row", new JsonArray(Hit(2, 0, 13, "Ada;Kündigung", [0], sheet: "Q1 ä"), Hit(2, 0, 13, "Bob;kündigung erfolgt", [0], sheet: "Q2 日本")), new JsonArray(Searched(1, 2, "Q1 ä"), Searched(1, 2, "Q2 日本")), sheetNames: sheets));
        this.runtime.AnswerNextSearch(Found("xlsx", "row", new JsonArray(Hit(2, 0, 13, "Ada;Kündigung", [0], sheet: "Q1 ä")), new JsonArray(Searched(1, 2, "Q1 ä")), sheetNames: sheets));

        var whole = await this.SearchAsync($$"""{"path":"{{FOLDER}}/Mappe.xlsx","phrases":["Kündigung"]}""");
        var firstSheet = await this.SearchAsync($$"""{"path":"{{FOLDER}}/Mappe.xlsx","phrases":["Kündigung"],"sheet":"Q1 a{{"\u0308"}}"}""");

        using (Assert.EnterMultipleScope())
        {
            Assert.That(whole.JsonContent!["hits"]!.ToJsonString(), Is.EqualTo(new JsonArray(
                new JsonObject { ["sheet"] = "Q1 ä", ["row"] = 2, ["excerpt"] = "Ada;Kündigung" },
                new JsonObject { ["sheet"] = "Q2 日本", ["row"] = 2, ["excerpt"] = "Bob;kündigung erfolgt" }).ToJsonString()));

            Assert.That(whole.JsonContent!["searched"]!.ToJsonString(), Is.EqualTo(new JsonArray(new JsonObject { ["sheet"] = "Q1 ä", ["from"] = 1, ["to"] = 2 }, new JsonObject { ["sheet"] = "Q2 日本", ["from"] = 1, ["to"] = 2 }).ToJsonString()));
            Assert.That(whole.JsonContent!["has_more"]!.GetValue<bool>(), Is.False);
            Assert.That(this.runtime.RequestedSearches[1]["sheet"], Is.EqualTo("Q1 a\u0308"), "The runtime finds the sheet in either normalization.");
            Assert.That(NextOf(firstSheet)["sheet"], Is.EqualTo("Q2 日本"), "The next names the sheet which follows, as for Read File.");
            Assert.That(whole.Sources.Select(source => source.Title.Normalize()), Is.EqualTo(new[] { $"{FOLDER}/Mappe.xlsx" }));
            Assert.That(whole.Passages.Select(passage => passage.SheetName), Is.EqualTo(new[] { "Q1 ä", "Q2 日本" }), "Rows start anew in every sheet, so each hit names its sheet.");
            Assert.That(whole.Passages.Select(passage => passage.ChunkNumber), Is.EqualTo(new int?[] { 1, 2 }), "The sheets follow the order of the workbook.");
            Assert.That(whole.Passages.Select(passage => passage.StartRow), Is.EqualTo(new int?[] { 2, 2 }));
        }
    }

    [Test]
    public async Task AWholeResultForAWorkbookHoldsItsFieldsInOrder()
    {
        await this.WriteFileAsync("Mappe.xlsx", "XLSX");
        this.runtime.AnswerNextSearch(Found("xlsx", "row", new JsonArray(Hit(2, 1_250, 1_263, "…Ada;Kündigung…", [1, 0], sheet: "Q1 ä")), new JsonArray(Searched(2, 4, "Q1 ä")), sheetNames: ["Q1 ä", "Q2 日本"], moreFollows: true));

        var result = await this.SearchAsync($$"""{"path":"{{FOLDER}}/Mappe.xlsx","phrases":["Kündigung","Ada"],"sheet":"Q1 ä","from":2,"to":4}""");

        Assert.That(result.ToModelContent().Normalize(), Is.EqualTo("""{"path":"Projekte ä ß 日本/Mappe.xlsx","format":"xlsx","unit":"row","sheets":["Q1 ä","Q2 日本"],"searched":[{"sheet":"Q1 ä","from":2,"to":4}],"hits":[{"sheet":"Q1 ä","row":2,"skip_characters":1250,"excerpt":"…Ada;Kündigung…","phrases":["Ada","Kündigung"]}],"has_more":true,"next":{"path":"Projekte ä ß 日本/Mappe.xlsx","phrases":["Kündigung","Ada"],"sheet":"Q1 ä","from":5}}"""));
    }

    [Test]
    public async Task PagesWhichCannotBeReadAndAnotherFormatAreNoted()
    {
        await this.WriteFileAsync("Bericht.pdf", "PDF");
        this.runtime.AnswerNextSearch("""{"format":"pptx","unit":"slide","unit_count":9,"hits":[],"searched":[{"from":1,"to":5}],"resume":{"from":6,"sheet":null,"skip_characters":0},"ran_out_of_time":true,"more_follows":true,"failed_pages":[2,3],"detected_format":"pptx","findings":[],"redacted_count":0}""");

        var result = await this.SearchAsync($$"""{"path":"{{FOLDER}}/Bericht.pdf","phrases":["Kündigung"],"to":8}""");

        Assert.That(result.ToModelContent().Normalize(), Is.EqualTo("""{"path":"Projekte ä ß 日本/Bericht.pdf","format":"pptx","unit":"slide","slide_count":9,"searched":[{"from":1,"to":5}],"hits":[],"has_more":true,"next":{"path":"Projekte ä ß 日本/Bericht.pdf","phrases":["Kündigung"],"from":6,"to":8},"issues":["The search stopped before the end of the file to answer in time. next searches on where it stopped.","The pages 2, 3 could not be read, so they were not searched.","The content of the file does not match its extension. It was read as pptx."]}"""));
    }

    [TestCase("""{"path":"Projekte ä ß 日本/Fehlt.txt","phrases":["a"]}""", "No file exists at")]
    [TestCase("""{"path":"Projekte ä ß 日本/Vertrag.txt"}""", "Missing required argument 'phrases'")]
    [TestCase("""{"path":"Projekte ä ß 日本/Vertrag.txt","phrases":[]}""", "must be a list of 1 to 5 strings")]
    [TestCase("""{"path":"Projekte ä ß 日本/Vertrag.txt","phrases":["a","b","c","d","e","f"]}""", "must hold at most 5 values")]
    [TestCase("""{"path":"Projekte ä ß 日本/Vertrag.txt","phrases":["\u00AD"]}""", "holds no character which the tool can search for")]
    [TestCase("""{"path":"Projekte ä ß 日本/Vertrag.txt","phrases":["Kündigung","\u200B \uFE0F"]}""", "holds no character which the tool can search for")]
    [TestCase("""{"path":"Projekte ä ß 日本/Vertrag.txt","phrases":["\uDB40\uDC49\uDB40\uDC67"]}""", "holds no character which the tool can search for")]
    [TestCase("""{"path":"Projekte ä ß 日本/Vertrag.txt","phrases":["a"],"from":5,"to":2}""", "must not lie behind argument 'to'")]
    public async Task AnInvalidCallIsRefusedBeforeAnythingIsRead(string json, string expectedReason)
    {
        await this.WriteFileAsync("Vertrag.txt", "Kündigung");

        var exception = await Assert.ThrowsAsync<ArgumentException>(async () => await this.SearchAsync(json));

        using (Assert.EnterMultipleScope())
        {
            Assert.That(exception!.Message, Does.Contain(expectedReason));
            Assert.That(this.runtime.ReadFiles, Is.Empty);
        }
    }

    [Test]
    public async Task ARefusalOfTheRuntimeTellsTheModelWhy()
    {
        await this.WriteFileAsync("Vertrag.txt", "Kündigung");
        this.runtime.AnswerNextSearch("""{"code":"RANGE_OUT_OF_BOUNDS","message":"The part starts at 9, behind the end of the file.","unit":"line","last_unit":4}""", HttpStatusCode.UnprocessableEntity);
        this.runtime.AnswerNextSearch("""{"code":"INVALID_REQUEST","message":"Phrase 1 holds a line break."}""", HttpStatusCode.UnprocessableEntity);

        var behindTheEnd = await Assert.ThrowsAsync<ArgumentException>(async () => await this.SearchAsync($$"""{"path":"{{FOLDER}}/Vertrag.txt","phrases":["Kündigung"],"from":9}"""));
        var refused = await Assert.ThrowsAsync<ArgumentException>(async () => await this.SearchAsync($$"""{"path":"{{FOLDER}}/Vertrag.txt","phrases":["Kündigung"]}"""));

        using (Assert.EnterMultipleScope())
        {
            Assert.That(behindTheEnd!.Message, Is.EqualTo("Argument 'from' lies behind the end of the file, whose last line is 4."), "The model learns where the file ends, as from Read File.");
            Assert.That(refused!.Message, Is.EqualTo("Phrase 1 holds a line break."));
        }
    }

    [Test]
    public async Task AFileInALocalDataSourceDemandsItsLevel()
    {
        await this.WriteFileAsync("Vertrag.txt", "Kündigung");
        this.runtime.AnswerNextSearch(Found("text", "line", new JsonArray(Hit(1, 0, 9, "Kündigung", [0])), new JsonArray(Searched(1, 1))));
        this.settingsManager.ConfigurationData.DataSources.Add(new DataSourceLocalDirectory
        {
            Id = "secret-id",
            Name = "Geheim",
            Type = DataSourceType.LOCAL_DIRECTORY,
            Path = this.projects,
            ConfidenceLevel = ConfidenceLevel.HIGH,
            OutboundDataRestriction = OutboundDataRestriction.ONLY_CONFIGURED_SERVICES
        });

        var exception = await Assert.ThrowsAsync<ToolExecutionBlockedException>(async () => await this.SearchAsync($$"""{"path":"{{FOLDER}}/Vertrag.txt","phrases":["Kündigung"]}""", providerConfidence: ConfidenceLevel.MEDIUM));
        var beforehand = await DescribedToolCall.RefusalOf<ToolExecutionBlockedException>(this.Tool(), $$"""{"path":"{{FOLDER}}/Vertrag.txt","phrases":["Kündigung"]}""", DescribedToolCall.Context(CHAT_FOLDERS_ONLY, new ChatThread { Folders = [ChatFolders.Read(this.projects)] }, ConfidenceLevel.MEDIUM, this.settingsManager));
        var nothingReadBelowTheLevel = this.runtime.ReadFiles.Count == 0;
        var result = await this.SearchAsync($$"""{"path":"{{FOLDER}}/Vertrag.txt","phrases":["Kündigung"]}""");

        using (Assert.EnterMultipleScope())
        {
            Assert.That(exception!.Message, Is.EqualTo("The file lies in a data source which the current AI model may not see, so AI Studio did not read it."));
            Assert.That(beforehand, Is.EqualTo(exception.Message));
            Assert.That(nothingReadBelowTheLevel, Is.True);
            Assert.That(result.RequiredProviderConfidence, Is.EqualTo(ConfidenceLevel.HIGH));
            Assert.That(result.RequiredOutboundDataRestriction.Restriction, Is.EqualTo(OutboundDataRestriction.ONLY_CONFIGURED_SERVICES));
        }
    }

    [Test]
    public async Task ASearchWithoutHitsRestrictsTheChatAndNamesTheFile()
    {
        await this.WriteFileAsync("Vertrag.txt", "Laufzeit: zwei Jahre");
        this.runtime.AnswerNextSearch(Found("text", "line", new JsonArray(), new JsonArray(Searched(1, 1))));

        var result = await this.SearchAsync($$"""{"path":"{{FOLDER}}/Vertrag.txt","phrases":["Kündigung"]}""");

        using (Assert.EnterMultipleScope())
        {
            Assert.That(result.JsonContent!["hits"]!.AsArray(), Is.Empty);
            Assert.That(result.RequiredProviderConfidence, Is.EqualTo(ConfidenceLevel.MEDIUM));
            Assert.That(result.RequiredOutboundDataRestriction.Restriction, Is.EqualTo(OutboundDataRestriction.ONLY_LINKS_FROM_CHAT), "That a file does not mention something tells about it as well.");
            Assert.That(result.RequiredOutboundDataRestriction.Origin, Is.EqualTo(OutboundDataOrigin.LOCAL_FILES));
            Assert.That(result.Sources.Select(source => source.Title.Normalize()), Is.EqualTo(new[] { $"{FOLDER}/Vertrag.txt" }));
            Assert.That(result.Passages, Is.Empty, "Without hits, the AI got nothing of the file to read.");
        }
    }

    [Test]
    public async Task HitsWhichDoNotFitIntoTheRoomGoToTheNextCall()
    {
        var context = this.Context(KnownWindow(4_000));
        var room = (await this.contextWindowRoom.MeasureAsync(context, CancellationToken.None)).Tokens!.Value;
        var lineLength = Math.Clamp(room * FakeRuntime.CHARACTERS_PER_TOKEN * 2 / FilePhraseSearcher.MAX_HITS, 50, 900);
        await this.WriteFileAsync("Groß.txt", "Treffer");
        var hits = new JsonArray([..Enumerable.Range(1, 21).Select(line => (JsonNode)Hit(line, 0, 10, $"{line:D2} Treffer {new string('x', lineLength)}", [0]))]);
        this.runtime.AnswerNextSearch(Found("text", "line", hits, new JsonArray(Searched(1, 21))));

        using var arguments = JsonDocument.Parse($$"""{"path":"{{FOLDER}}/Groß.txt","phrases":["Treffer"]}""");
        var result = await this.Tool().ExecuteAsync(arguments.RootElement, context);

        var lines = LinesOf(result);
        using (Assert.EnterMultipleScope())
        {
            Assert.That(lines, Has.Count.InRange(1, FilePhraseSearcher.MAX_HITS - 1));
            Assert.That(FakeRuntime.CountTokens(result.JsonContent!.ToJsonString()), Is.LessThanOrEqualTo(room), "The result fits into the room.");
            Assert.That(NextOf(result)["from"], Is.EqualTo((lines[^1] + 1).ToString(CultureInfo.InvariantCulture)), "The next call starts at the first hit left out.");
            Assert.That(result.JsonContent!["searched"]!.ToJsonString(), Is.EqualTo(new JsonArray(Searched(1, lines[^1])).ToJsonString()), "The lines behind the last hit returned count as not searched.");
            Assert.That(result.Passages.Select(passage => passage.StartLine), Is.EqualTo(lines.Select(line => (int?)line)), "Only the hits the AI got become passages.");
        }
    }

    [Test]
    public async Task WithoutRoomNothingIsSearched()
    {
        await this.WriteFileAsync("Vertrag.txt", "Kündigung");
        var question = new ContentText { Text = new string('q', 8_000) };
        var chat = new ChatThread { Folders = [ChatFolders.Read(this.projects)], Blocks = [new ContentBlock { ContentType = ContentType.TEXT, Role = ChatRole.USER, Content = question }] };

        using var arguments = JsonDocument.Parse($$"""{"path":"{{FOLDER}}/Vertrag.txt","phrases":["Kündigung"]}""");
        var exception = await Assert.ThrowsAsync<ToolExecutionBlockedException>(async () => await this.Tool().ExecuteAsync(arguments.RootElement, this.Context(KnownWindow(1_000), chat)));

        using (Assert.EnterMultipleScope())
        {
            Assert.That(exception!.Message, Does.StartWith("The context window of the current AI model is nearly full"));
            Assert.That(this.runtime.ReadFiles, Is.Empty);
        }
    }

    [Test]
    public void AHitInAFileWithoutUnitsNamesTheCharactersInFrontOfIt()
    {
        var facts = new FileFacts("html", FileReadUnit.CHARACTER, null, []);
        var hits = new[] { new FilePhraseHit(null, null, 1_200, 1_215, "…die Kündigung gilt…", [0], 1_200) };

        var json = SearchInFileTool.DescribeResult("~/Seite.html", facts, ["Kündigung"], [], hits, new FilePartRequest(SkipCharacters: 1_500), []);
        var sources = SearchInFileTool.SourcesOf("~/Seite.html", "/home/user/Seite.html", facts, hits);
        var passages = SearchInFileTool.PassagesOf("~/Seite.html", "/home/user/Seite.html", facts, hits);
        var next = FilePhraseSearcher.NextOf(new FileTextSearchResponse { Resume = new FileTextSearchResume { SkipCharacters = 5_000 } }, facts, new FilePartRequest());

        using (Assert.EnterMultipleScope())
        {
            Assert.That(json["searched"], Is.Null, "A file without units has no ranges.");
            Assert.That(json["hits"]!.ToJsonString(), Is.EqualTo(new JsonArray(new JsonObject { ["skip_characters"] = 1_200, ["excerpt"] = "…die Kündigung gilt…" }).ToJsonString()), "read_file reads from there with skip_characters.");
            Assert.That(json["next"]!.ToJsonString(), Is.EqualTo(new JsonObject { ["path"] = "~/Seite.html", ["phrases"] = new JsonArray("Kündigung"), ["skip_characters"] = 1_500 }.ToJsonString()));
            Assert.That(sources.Select(source => source.Title), Is.EqualTo(new[] { "~/Seite.html" }));
            Assert.That(passages.Single().Text, Is.EqualTo("…die Kündigung gilt…"));
            Assert.That(passages.GetLocation(), Is.Null, "A file without units gives no place in it.");
            Assert.That(passages.Single().SourceUrl, Is.EqualTo(sources[0].URL));
            Assert.That(next, Is.EqualTo(new FilePartRequest(SkipCharacters: 5_000)), "A search which ran out of time goes on behind the characters it searched.");
        }
    }

    /// <remarks>
    /// A search for one word may find it on many pages, in several calls. The list of sources keeps one entry per file, so
    /// its title names every page, those which follow each other as one range, and each range opens the file there.
    /// </remarks>
    [Test]
    public void TheHitsOfSeveralSearchesInAPdfFileNameTheirPagesInOneSource()
    {
        var facts = new FileFacts("pdf", FileReadUnit.PAGE, 120, []);
        const string FULL_PATH = "/home/user/Geschäftsbericht ä 日本.pdf";
        var answer = new ContentText();
        foreach (var pages in new[] { new[] { 11, 12 }, [13, 33] })
        {
            IReadOnlyList<FilePhraseHit> hits = [..pages.Select(page => new FilePhraseHit(page, null, 0, 3, $"USA auf Seite {page}", [0], 0))];
            answer.AddSources(SearchInFileTool.SourcesOf("~/Geschäftsbericht ä 日本.pdf", FULL_PATH, facts, hits), SearchInFileTool.PassagesOf("~/Geschäftsbericht ä 日本.pdf", FULL_PATH, facts, hits));
        }

        using (Assert.EnterMultipleScope())
        {
            Assert.That(answer.Sources, Has.Count.EqualTo(1), "One file is one source.");
            Assert.That(answer.Sources[0].URL, Does.EndWith("#page=11"), "The source opens the file at the first hit.");
            Assert.That(answer.SourcePassages.Select(passage => passage.SourceUrl[passage.SourceUrl.IndexOf('#', StringComparison.Ordinal)..]), Is.EqualTo(new[] { "#page=11", "#page=12", "#page=13", "#page=33" }), "Each hit opens the file at its page.");
            Assert.That(answer.SourcePassages.GetLocation()!.Ranges, Is.EqualTo(new[] { new LocationRange(11, 13), new LocationRange(33, 33) }));
            Assert.That(answer.Sources[0].Title, Is.EqualTo($"~/Geschäftsbericht ä 日本.pdf ({answer.SourcePassages.GetLocationLabel()})"));
        }
    }

    [TestCase("""{"path":"Projekte ä ß 日本/Bericht.pdf","phrases":["Kündigung","Laufzeit"]}""", new[] { "The AI wants to search the file '{0}' for: {1}." })]
    [TestCase("""{"path":"Projekte ä ß 日本/Bericht.pdf","phrases":["Kündigung"],"from":10,"to":12}""", new[] { "The AI wants to search the file '{0}' for: {1}.", "It searches only pages {0} to {1}." })]
    [TestCase("""{"path":"Projekte ä ß 日本/Mappe.xlsx","phrases":["Kündigung"],"sheet":"Q1"}""", new[] { "The AI wants to search the file '{0}' for: {1}.", "It searches only the sheet '{0}'." })]
    [TestCase("""{"path":"Projekte ä ß 日本/Mappe.xlsx","phrases":["Kündigung"],"sheet":"Q1","from":5,"skip_characters":40}""", new[] { "The AI wants to search the file '{0}' for: {1}.", "It searches only the sheet '{1}', from row {0} on.", "The AI searched the first {0} characters where the search starts already, so it goes on behind them." })]
    public async Task TheUserConfirmsTheFullPathAndThePhrases(string json, string[] expectedSentences)
    {
        var pdf = await this.WriteFileAsync("Bericht.pdf", "PDF");
        var workbook = await this.WriteFileAsync("Mappe.xlsx", "XLSX");
        using var arguments = JsonDocument.Parse(json);

        var description = await this.Tool().DescribeCallAsync(arguments.RootElement, new ToolCallDescriptionContext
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
            Assert.That(description!.Sentences.Select(sentence => sentence.Template), Is.EqualTo(expectedSentences));
            Assert.That(description.Sentences[0].Values[0].Items, Is.EqualTo(new[] { json.Contains("Mappe") ? workbook : pdf }), "The user sees the full path, which the model never learns.");
            Assert.That(description.Sentences[0].Values[1].Items, Is.EqualTo(json.Contains("Laufzeit") ? new[] { "Kündigung", "Laufzeit" } : new[] { "Kündigung" }));
        }
    }

    /// <summary>
    /// What the runtime found, in its wire format, see FileTextSearchResponse. A resume means that it ran out of time.
    /// </summary>
    private static string Found(string format, string unit, JsonArray hits, JsonArray searched, int? unitCount = null, string[]? sheetNames = null, bool moreFollows = false, JsonObject? resume = null)
    {
        var found = new JsonObject { ["format"] = format, ["unit"] = unit };
        if (unitCount is { } count)
            found["unit_count"] = count;

        if (sheetNames is not null)
            found["sheet_names"] = new JsonArray([..sheetNames.Select(name => (JsonNode)name)]);

        found["hits"] = hits;
        found["searched"] = searched;
        if (resume is not null)
            found["resume"] = resume;

        found["ran_out_of_time"] = resume is not null;
        found["more_follows"] = moreFollows;
        found["failed_pages"] = new JsonArray();
        found["findings"] = new JsonArray();
        found["redacted_count"] = 0;
        return found.ToJsonString();
    }

    /// <summary>
    /// A hit as the runtime sends it, see FileTextSearchHit. A search which goes on in front of it skips the characters
    /// in front of its excerpt, unless the test says otherwise.
    /// </summary>
    private static JsonObject Hit(int unit, int start, int end, string excerpt, int[] phraseIndexes, string? sheet = null)
    {
        var hit = new JsonObject { ["unit"] = unit };
        if (sheet is not null)
            hit["sheet"] = sheet;

        hit["start"] = start;
        hit["end"] = end;
        hit["excerpt"] = excerpt;
        hit["phrase_indexes"] = new JsonArray([..phraseIndexes.Select(index => (JsonNode)index)]);
        hit["resume_skip_characters"] = start;
        return hit;
    }

    /// <summary>
    /// Hits on lines which follow each other, one on each.
    /// </summary>
    private static JsonArray HitsOnLines(int first, int count) => new([..Enumerable.Range(first, count).Select(line => (JsonNode)Hit(line, 0, 7, $"Zeile {line}: Treffer ä", [0]))]);

    /// <summary>
    /// A range of units searched, as the runtime sends it.
    /// </summary>
    private static JsonObject Searched(int from, int to, string? sheet = null)
    {
        var range = new JsonObject();
        if (sheet is not null)
            range["sheet"] = sheet;

        range["from"] = from;
        range["to"] = to;
        return range;
    }

    private static List<string> PhrasesOf(NameValueCollection query)
    {
        using var phrases = JsonDocument.Parse(query["phrases"]!);
        return [..phrases.RootElement.EnumerateArray().Select(phrase => phrase.GetString()!)];
    }

    private static List<int> LinesOf(ToolExecutionResult result) => [..result.JsonContent!["hits"]!.AsArray().Select(hit => hit!["line"]!.GetValue<int>())];

    private static List<string> ExcerptsOf(ToolExecutionResult result) => [..result.JsonContent!["hits"]!.AsArray().Select(hit => hit!["excerpt"]!.GetValue<string>())];

    private static Dictionary<string, string> NextOf(ToolExecutionResult result) => result.JsonContent!["next"]!.AsObject().ToDictionary(property => property.Key, property => property.Value is JsonArray array ? array.ToJsonString() : property.Value!.ToString().Normalize());

    private static AIStudio.Settings.Provider KnownWindow(int contextWindowTokens) => AIStudio.Settings.Provider.NONE with
    {
        UsedLLMProvider = LLMProviders.SELF_HOSTED,
        IsSelfHosted = true,
        Model = CHAT_MODEL,
        CapabilityOverrides = new ProviderCapabilityOverrides { ContextWindowTokens = contextWindowTokens }
    };

    private SearchInFileTool Tool() => new(null!, null!, this.rustService, null!, this.contextWindowRoom, this.guardService, NullLogger<SearchInFileTool>.Instance);

    private async Task<string> WriteFileAsync(string name, string content)
    {
        var path = Path.Combine(this.projects, name);
        await File.WriteAllTextAsync(path, content);
        return path;
    }

    private async Task<ToolExecutionResult> SearchAsync(string json, ConfidenceLevel providerConfidence = ConfidenceLevel.HIGH)
    {
        using var arguments = JsonDocument.Parse(json);
        return await this.Tool().ExecuteAsync(arguments.RootElement, this.Context(AIStudio.Settings.Provider.NONE, providerConfidence: providerConfidence));
    }

    private ToolExecutionContext Context(AIStudio.Settings.Provider provider, ChatThread? chat = null, ConfidenceLevel providerConfidence = ConfidenceLevel.HIGH) => new()
    {
        Definition = this.Tool().GetDefinition(),
        ChatThread = chat ?? new ChatThread { Folders = [ChatFolders.Read(this.projects)] },
        Provider = new NoProvider(),
        ProviderSettings = provider,
        SettingsManager = this.settingsManager,
        SettingsValues = CHAT_FOLDERS_ONLY,
        MinimumProviderConfidence = ConfidenceLevel.MEDIUM,
        ProviderConfidence = providerConfidence
    };
}