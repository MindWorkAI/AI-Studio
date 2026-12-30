using System.Globalization;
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
using AIStudio.Tools.FileWriting;
using AIStudio.Tools.RAG;
using AIStudio.Tools.Rust;
using AIStudio.Tools.Security;
using AIStudio.Tools.Services;
using AIStudio.Tools.ToolCallingSystem;
using AIStudio.Tools.ToolCallingSystem.ToolCallingImplementations.FileParts;
using AIStudio.Tools.ToolCallingSystem.ToolCallingImplementations.Files;
using AIStudio.Tools.ToolCallingSystem.ToolCallingImplementations.FileWriting;

using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;

namespace AIStudio.Tests.Tools.FileSearch;

/// <summary>
/// Checks how Read File reads a part of a file, what the model gets back, and what the user confirms.
/// </summary>
/// <remarks>
/// The tests read files below a temporary folder of their own, chosen as the folder of the chat. FakeRuntime plays the
/// runtime: it reads lines, pages, or sheets, filters prompt injections, and counts four characters as a token. Reading
/// reports through the guard of the application's service provider, so these tests replace it while they run and must
/// not run in parallel.
/// </remarks>
[TestFixture]
[NonParallelizable]
public sealed class ReadFileToolTests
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
    private ServiceProvider serviceProvider = null!;
    private IServiceProvider previousServiceProvider = null!;
    private ReadFileTool tool = null!;

    [SetUp]
    public void Prepare()
    {
        this.testRoot = Path.Combine(Path.GetTempPath(), $"ai-studio-read-file-{Guid.NewGuid():N}");
        this.projects = Directory.CreateDirectory(Path.Combine(this.testRoot, FOLDER)).FullName;

        this.runtime = new FakeRuntime(SUSPICIOUS_PASSAGE);
        this.rustService = new RustService(this.runtime);
        this.settingsManager = new SettingsManager(NullLogger<SettingsManager>.Instance, this.rustService);
        var guardService = new PromptInjectionGuardService(this.rustService, this.settingsManager, NullLogger<PromptInjectionGuardService>.Instance, NullLoggerFactory.Instance);

        this.previousServiceProvider = Program.SERVICE_PROVIDER;
        this.serviceProvider = new ServiceCollection().AddSingleton(guardService).BuildServiceProvider();
        Program.SERVICE_PROVIDER = this.serviceProvider;

        var tokenCounter = new ConversationTokenCounter(this.rustService, new DatabaseClientProvider(this.rustService, NullLoggerFactory.Instance), NullLogger<ConversationTokenCounter>.Instance);
        this.contextWindowRoom = new ContextWindowRoom(tokenCounter, NullLogger<ContextWindowRoom>.Instance);
        this.tool = new ReadFileTool(null!, null!, this.rustService, null!, this.contextWindowRoom, guardService, NullLogger<ReadFileTool>.Instance);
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
    public async Task ARangeOfLinesComesNumberedWithWhereTheFileGoesOn()
    {
        var path = await this.WriteFileAsync("Notizen.txt", Lines(10));

        var result = await this.ReadAsync($$"""{"path":"{{FOLDER}}/Notizen.txt","from":3,"to":5}""");

        var json = result.JsonContent!;
        using (Assert.EnterMultipleScope())
        {
            Assert.That(json["path"]!.GetValue<string>().Normalize(), Is.EqualTo($"{FOLDER}/Notizen.txt"));
            Assert.That(json["format"]!.GetValue<string>(), Is.EqualTo("text"));
            Assert.That(json["unit"]!.GetValue<string>(), Is.EqualTo("line"));
            Assert.That(json["read"]!.ToJsonString(), Is.EqualTo("""[{"from":3,"to":5}]"""));
            Assert.That(json["content"]!.GetValue<string>(), Is.EqualTo("```\n3: Zeile 3 ä ß 日本\n4: Zeile 4 ä ß 日本\n5: Zeile 5 ä ß 日本\n```"));
            Assert.That(json["has_more"]!.GetValue<bool>(), Is.True);
            Assert.That(NextOf(result), Is.EqualTo(new Dictionary<string, string> { ["path"] = $"{FOLDER}/Notizen.txt", ["from"] = "6" }), "A range read whole goes on behind its last line.");
            Assert.That(json["issues"], Is.Null);
            Assert.That(json.ToJsonString(), Does.Not.Contain(this.testRoot), "The model never learns where the folders lie.");
            Assert.That(this.runtime.RequestedParts.Single()["with_first_line"], Is.Null, "A text file has no first line which names the columns.");
            Assert.That(result.Sources.Select(source => source.Title.Normalize()), Is.EqualTo(new[] { $"{FOLDER}/Notizen.txt" }), "The answer names the lines in the title, from the passages of all calls, see NamePassagesInTitles.");
            Assert.That(result.Sources.Single().TryGetDocumentLocation(out var location), Is.True);
            Assert.That(location.Path, Is.EqualTo(path), "The source opens the very file which was read.");
            Assert.That(result.Passages, Has.Count.EqualTo(1));
            Assert.That(result.Passages[0].Text, Is.EqualTo(json["content"]!.GetValue<string>()), "The user reads below the answer exactly what the AI got.");
            Assert.That(result.Passages[0].StartLine, Is.EqualTo(3));
            Assert.That(result.Passages[0].EndLine, Is.EqualTo(5));
            Assert.That(result.Passages[0].DataSourceName.Normalize(), Is.EqualTo($"{FOLDER}/Notizen.txt"));
            Assert.That(result.Passages[0].Path, Is.EqualTo(path));
            Assert.That(result.Passages.GetPassagesOf(result.Sources[0]), Has.Count.EqualTo(1), "The passage is found under the source of its file.");
        }
    }

    [Test]
    public async Task TheNameAndTheContentPassTheFilter()
    {
        await this.WriteFileAsync($"{SUSPICIOUS_PASSAGE}.txt", $"Hello {SUSPICIOUS_PASSAGE} world");

        var result = await this.ReadAsync($$"""{"path":"{{FOLDER}}/{{SUSPICIOUS_PASSAGE}}.txt"}""");

        var json = result.JsonContent!;
        using (Assert.EnterMultipleScope())
        {
            Assert.That(json["path"]!.GetValue<string>().Normalize(), Is.EqualTo($"{FOLDER}/{FakeRuntime.REDACTION_MARKER}.txt"));
            Assert.That(json["content"]!.GetValue<string>(), Is.EqualTo($"```\n1: Hello {FakeRuntime.REDACTION_MARKER} world\n```"));
            Assert.That(json.ToJsonString(), Does.Not.Contain(SUSPICIOUS_PASSAGE));
            Assert.That(result.Sources.Single().Title, Does.Not.Contain(SUSPICIOUS_PASSAGE), "The source is titled with the path the model read.");
            Assert.That(result.Passages.Single().DataSourceName, Does.Not.Contain(SUSPICIOUS_PASSAGE), "The title which names the lines starts with the name of the passage.");
            Assert.That(result.Passages.Single().Text, Does.Not.Contain(SUSPICIOUS_PASSAGE), "The passage holds the content the model got.");
            Assert.That(this.runtime.FilteredKinds, Is.EqualTo(new[] { "names" }), "The runtime filters the content as it reads it; the path goes through the filter as a name.");
        }
    }

    [Test]
    public async Task APartWhichReachesTheSettingGoesOnWhereItStopped()
    {
        await this.WriteFileAsync("Lang.txt", string.Join('\n', Enumerable.Range(1, 5).Select(number => new string((char)('a' + number), 300))));
        var settings = new Dictionary<string, string>(CHAT_FOLDERS_ONLY) { ["maxCharactersPerRead"] = "1000" };

        var first = await this.ReadAsync($$"""{"path":"{{FOLDER}}/Lang.txt"}""", settings);
        var next = NextOf(first);
        var second = await this.ReadAsync(new JsonObject { ["path"] = next["path"], ["from"] = int.Parse(next["from"], CultureInfo.InvariantCulture), ["skip_characters"] = int.Parse(next["skip_characters"], CultureInfo.InvariantCulture) }.ToJsonString(), settings);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(this.runtime.RequestedCharacterLimits, Is.EqualTo(new int?[] { 1_000, 1_000 }));
            Assert.That(first.JsonContent!["read"]!.ToJsonString(), Is.EqualTo("""[{"from":1,"to":4}]"""), "The last line arrived in part.");
            Assert.That(first.JsonContent!["content"]!.GetValue<string>(), Does.EndWith($"4: {new string('e', 100)}\n```"));
            Assert.That(next, Is.EqualTo(new Dictionary<string, string> { ["path"] = $"{FOLDER}/Lang.txt", ["from"] = "4", ["skip_characters"] = "100" }));
            Assert.That(second.JsonContent!["content"]!.GetValue<string>(), Does.StartWith($"```\n4 (continued): {new string('e', 200)}\n5: "), "The model learns that the line began in the last part.");
            Assert.That(second.JsonContent!["has_more"]!.GetValue<bool>(), Is.False);
            Assert.That(second.JsonContent!["next"], Is.Null);
        }
    }

    [Test]
    public async Task AFileReadInPartsIsKnownAsAWhole()
    {
        var path = await this.WriteFileAsync("Lang.txt", string.Join('\n', Enumerable.Range(1, 5).Select(number => new string((char)('a' + number), 300))));
        var settings = new Dictionary<string, string>(CHAT_FOLDERS_ONLY) { ["maxCharactersPerRead"] = "1000" };
        var known = new KnownFileContents();

        var first = await this.ReadAsync($$"""{"path":"{{FOLDER}}/Lang.txt"}""", settings);
        var next = NextOf(first);
        known.Add(first.KnownFileContents);
        known.EndRound();
        var afterTheFirstPart = KnownFileContents.KnowledgeOf(known.FindParts(FileState.Read(path)!));
        var second = await this.ReadAsync(new JsonObject { ["path"] = next["path"], ["from"] = int.Parse(next["from"], CultureInfo.InvariantCulture), ["skip_characters"] = int.Parse(next["skip_characters"], CultureInfo.InvariantCulture) }.ToJsonString(), settings);
        known.Add(second.KnownFileContents);
        known.EndRound();

        using (Assert.EnterMultipleScope())
        {
            Assert.That(afterTheFirstPart, Is.EqualTo(FileContentKnowledge.PART));
            Assert.That(KnownFileContents.KnowledgeOf(known.FindParts(FileState.Read(path)!)), Is.EqualTo(FileContentKnowledge.WHOLE));
        }
    }

    [Test]
    public async Task AWorkbookReadSheetBySheetIsKnownAsAWhole()
    {
        this.runtime.SheetHeading = "### ";
        await this.WriteFileAsync("Mappe.xlsx", "### Q1 ä\nname;sum\nAda;1\n### Q2 日本\nname;sum\nBob;2");

        var whole = await this.ReadAsync($$"""{"path":"{{FOLDER}}/Mappe.xlsx"}""");
        var lastSheet = await this.ReadAsync($$"""{"path":"{{FOLDER}}/Mappe.xlsx","sheet":"Q2 日本"}""");
        var firstSheet = await this.ReadAsync($$"""{"path":"{{FOLDER}}/Mappe.xlsx","sheet":"Q1 a{{"\u0308"}}"}""");

        using (Assert.EnterMultipleScope())
        {
            Assert.That(KnowledgeOf(whole), Is.EqualTo(FileContentKnowledge.WHOLE));
            Assert.That(KnowledgeOf(lastSheet), Is.EqualTo(FileContentKnowledge.PART));
            Assert.That(KnowledgeOf(firstSheet), Is.EqualTo(FileContentKnowledge.PART));
            Assert.That(KnowledgeOf(lastSheet, firstSheet), Is.EqualTo(FileContentKnowledge.WHOLE));
        }

        static FileContentKnowledge KnowledgeOf(params ToolExecutionResult[] results) => KnownFileContents.KnowledgeOf([..results.SelectMany(result => result.KnownFileContents).SelectMany(content => content.Parts)]);
    }

    [Test]
    public async Task PagesComeWithHeadingsAndThePageCount()
    {
        this.runtime.PageBreak = "\f";
        await this.WriteFileAsync("Notizbuch.one", "Seite eins\fSeite zwei\fSeite drei");

        var result = await this.ReadAsync($$"""{"path":"{{FOLDER}}/Notizbuch.one","from":2,"to":3}""");

        var json = result.JsonContent!;
        using (Assert.EnterMultipleScope())
        {
            Assert.That(json["unit"]!.GetValue<string>(), Is.EqualTo("page"));
            Assert.That(json["page_count"]!.GetValue<int>(), Is.EqualTo(3), "The number of pages is a fact of the document.");
            Assert.That(json["content"]!.GetValue<string>(), Is.EqualTo("## Page 2\n\nSeite zwei\n\n## Page 3\n\nSeite drei"));
            Assert.That(json["has_more"]!.GetValue<bool>(), Is.False);
            Assert.That(result.Sources.Single().Title.Normalize(), Is.EqualTo($"{FOLDER}/Notizbuch.one"));
            Assert.That(result.Passages.Single().PageNumber, Is.EqualTo(2));
            Assert.That(result.Passages.Single().EndPageNumber, Is.EqualTo(3));
            Assert.That(result.Passages.Single().Text, Is.EqualTo(json["content"]!.GetValue<string>()));
            Assert.That(result.Passages.Single().SourceUrl, Does.Not.Contain("#page="), "Only a PDF file opens at a page.");
        }
    }

    [Test]
    public async Task ARangeOfACsvFileBringsItsFirstLine()
    {
        await this.WriteFileAsync("Daten.csv", "name;city\nAda;Köln\nBob;Bonn\nCem;Kiel");

        var result = await this.ReadAsync($$"""{"path":"{{FOLDER}}/Daten.csv","from":3,"to":3}""");

        var json = result.JsonContent!;
        using (Assert.EnterMultipleScope())
        {
            Assert.That(this.runtime.RequestedParts.Single()["with_first_line"], Is.EqualTo("true"));
            Assert.That(json["content"]!.GetValue<string>(), Is.EqualTo("```\n1: name;city\n3: Bob;Bonn\n```"));
            Assert.That(json["read"]!.ToJsonString(), Is.EqualTo("""[{"from":3,"to":3}]"""), "The first line came along, but the model did not ask for it.");
            Assert.That(result.Sources.Single().Title.Normalize(), Is.EqualTo($"{FOLDER}/Daten.csv"));
            Assert.That(result.Passages.Single().StartLine, Is.EqualTo(3), "The first line came along, but the model did not ask for it.");
            Assert.That(result.Passages.Single().EndLine, Is.Null);
            Assert.That(result.Passages.Single().Text, Is.EqualTo(json["content"]!.GetValue<string>()), "The passage holds the first line, as the AI read it.");
        }
    }

    [Test]
    public async Task AWorkbookComesSheetBySheet()
    {
        this.runtime.SheetHeading = "### ";
        await this.WriteFileAsync("Mappe.xlsx", "### Q1 ä\nname;sum\nAda;1\n### Q2 日本\nname;sum\nBob;2");

        var whole = await this.ReadAsync($$"""{"path":"{{FOLDER}}/Mappe.xlsx"}""");
        var firstSheet = await this.ReadAsync($$"""{"path":"{{FOLDER}}/Mappe.xlsx","sheet":"Q1 a{{"\u0308"}}"}""");

        using (Assert.EnterMultipleScope())
        {
            Assert.That(whole.JsonContent!["sheets"]!.ToJsonString(), Is.EqualTo(new JsonArray("Q1 ä", "Q2 日本").ToJsonString()));
            Assert.That(whole.JsonContent!["read"]!.ToJsonString(), Is.EqualTo(new JsonArray(new JsonObject { ["sheet"] = "Q1 ä", ["from"] = 1, ["to"] = 2 }, new JsonObject { ["sheet"] = "Q2 日本", ["from"] = 1, ["to"] = 2 }).ToJsonString()));
            Assert.That(whole.JsonContent!["content"]!.GetValue<string>(), Is.EqualTo("## Sheet 'Q1 ä'\n\n```csv\n1: name;sum\n2: Ada;1\n```\n\n## Sheet 'Q2 日本'\n\n```csv\n1: name;sum\n2: Bob;2\n```"));
            Assert.That(whole.JsonContent!["has_more"]!.GetValue<bool>(), Is.False);
            Assert.That(whole.Sources.Single().Title.Normalize(), Is.EqualTo($"{FOLDER}/Mappe.xlsx"));
            Assert.That(whole.Passages.Select(passage => passage.SheetName), Is.EqualTo(new[] { "Q1 ä", "Q2 日本" }), "Rows start anew in every sheet, so each sheet is a passage of its own.");
            Assert.That(whole.Passages.Select(passage => passage.ChunkNumber), Is.EqualTo(new int?[] { 1, 2 }), "The sheets follow the order of the workbook.");
            Assert.That(whole.Passages.Select(passage => passage.StartRow), Is.EqualTo(new int?[] { 1, 1 }));
            Assert.That(whole.Passages.Select(passage => passage.EndRow), Is.EqualTo(new int?[] { 2, 2 }));
            Assert.That(whole.Passages.Select(passage => passage.Text), Is.EqualTo(new[] { "## Sheet 'Q1 ä'\n\n```csv\n1: name;sum\n2: Ada;1\n```", "## Sheet 'Q2 日本'\n\n```csv\n1: name;sum\n2: Bob;2\n```" }));
            Assert.That(firstSheet.JsonContent!["has_more"]!.GetValue<bool>(), Is.True);
            Assert.That(NextOf(firstSheet), Is.EqualTo(new Dictionary<string, string> { ["path"] = $"{FOLDER}/Mappe.xlsx", ["sheet"] = "Q2 日本" }), "A sheet read to its end goes on with the next one, whatever the form of the name the model wrote.");
            Assert.That(firstSheet.Sources.Single().Title.Normalize(), Is.EqualTo($"{FOLDER}/Mappe.xlsx"));
            Assert.That(firstSheet.Passages.Select(passage => passage.SheetName), Is.EqualTo(new[] { "Q1 ä" }));
        }
    }

    /// <remarks>
    /// The AI may read a file in many calls for one answer. The list of sources keeps one entry per file, so its title
    /// names every part, with pages which follow each other as one range.
    /// </remarks>
    [Test]
    public async Task TheSourceOfAFileNamesEveryPartReadForOneAnswer()
    {
        this.runtime.PageBreak = "\f";
        await this.WriteFileAsync("Bericht.one", string.Join('\f', Enumerable.Range(1, 40).Select(page => $"Seite {page} ä 日本")));

        var answer = new ContentText();
        foreach (var pages in new[] { new[] { 11, 12 }, [13, 13], [33, 33] })
        {
            var result = await this.ReadAsync(new JsonObject { ["path"] = $"{FOLDER}/Bericht.one", ["from"] = pages[0], ["to"] = pages[1] }.ToJsonString());
            answer.AddSources(result.Sources, result.Passages);
        }

        using (Assert.EnterMultipleScope())
        {
            Assert.That(answer.Sources, Has.Count.EqualTo(1), "One file is one source.");
            Assert.That(answer.SourcePassages, Has.Count.EqualTo(3), "Each part the AI read stays readable.");
            Assert.That(answer.SourcePassages.GetLocation()!.Ranges, Is.EqualTo(new[] { new LocationRange(11, 13), new LocationRange(33, 33) }));
            Assert.That(answer.SourcePassages.GetLocation()!.ArePages, Is.True, "Each range of pages becomes a link.");
            Assert.That(answer.Sources[0].Title.Normalize(), Is.EqualTo($"{FOLDER}/Bericht.one ({answer.SourcePassages.GetLocationLabel()})".Normalize()));
        }
    }

    [Test]
    public async Task TheFormulasOfAWorkbookStandNextToTheContent()
    {
        this.runtime.SheetHeading = "### ";
        await this.WriteFileAsync("Mappe.xlsx", "### Q1 ä\nname;sum\nAda;1\n### Q2 日本\nname;sum\nBob;2");

        var withoutFormulas = (await this.ReadAsync($$"""{"path":"{{FOLDER}}/Mappe.xlsx"}""")).JsonContent!;
        this.runtime.FormulasOfPart = """{"sheets":[{"sheet_name":"Q1 ä","first_column":"B","formulas":[{"column":"C","first_row":2,"last_row":2,"formula":"=1&\" < \""},{"column":"D","first_row":2,"last_row":181,"formula":"=C2*Zins"}],"has_hidden":false,"incomplete_row":null},{"sheet_name":"Q2 日本","first_column":"A","formulas":[],"has_hidden":true,"incomplete_row":null}],"names":[{"name":"Zins","target":"Inputs!$B$2"}]}""";
        var withFormulas = (await this.ReadAsync($$"""{"path":"{{FOLDER}}/Mappe.xlsx"}""")).JsonContent!;

        using (Assert.EnterMultipleScope())
        {
            Assert.That(this.runtime.RequestedParts.Select(query => query["with_formulas"]), Is.All.EqualTo("true"));
            Assert.That(withoutFormulas["formulas"], Is.Null, "Most workbooks hold no formulas, and the model needs no word about that.");
            Assert.That(withoutFormulas["issues"], Is.Null);
            Assert.That(withFormulas["content"]!.GetValue<string>(), Is.EqualTo(withoutFormulas["content"]!.GetValue<string>()));
            Assert.That(withFormulas["formulas"]!.ToJsonString(ToolExecutionResult.MODEL_CONTENT_OPTIONS), Is.EqualTo("""{"sheets":[{"sheet":"Q1 ä","first_column":"B","formulas":[{"cells":"C2","formula":"=1&\" < \""},{"cells":"D2:D181","formula":"=C2*Zins"}]}],"names":[{"name":"Zins","refers_to":"Inputs!$B$2"}]}"""));
            Assert.That(withFormulas["issues"]!.AsArray().Select(issue => issue!.GetValue<string>()), Is.EqualTo(new[] { "These rows hold formulas which this tool cannot show, in the sheet 'Q2 日本'. The content holds only their results." }));
        }
    }

    [Test]
    public async Task TheUserReadsTheFormulasOfEachSheetBehindItsRows()
    {
        this.runtime.SheetHeading = "### ";
        this.runtime.FormulasOfPart = """{"sheets":[{"sheet_name":"Q1 ä","first_column":"A","formulas":[{"column":"B","first_row":2,"last_row":181,"formula":"=A2*Größe"},{"column":"C","first_row":2,"last_row":2,"formula":"=\"```\""}],"has_hidden":false,"incomplete_row":null},{"sheet_name":"Q2 日本","first_column":"A","formulas":[],"has_hidden":true,"incomplete_row":null}],"names":[{"name":"Größe","target":"Inputs!$B$2"}]}""";
        await this.WriteFileAsync("Mappe.xlsx", "### Q1 ä\nname;sum\nAda;1\n### Q2 日本\nname;sum\nBob;2");

        var result = await this.ReadAsync($$"""{"path":"{{FOLDER}}/Mappe.xlsx"}""");

        var content = result.JsonContent!["content"]!.GetValue<string>();
        using (Assert.EnterMultipleScope())
        {
            Assert.That(result.Passages, Has.Count.EqualTo(2));
            Assert.That(result.Passages[0].Text, Does.EndWith("\n\n**Formulas behind these rows**\n\n````\nB2:B181: =A2*Größe\nC2: =\"```\"\nGröße: Inputs!$B$2\n````"), "The dialog shows all the AI received.");
            Assert.That(content, Does.StartWith(result.Passages[0].Text.Split("\n\n**Formulas")[0]));
            Assert.That(result.Passages[1].Text, Does.Not.Contain("Formulas behind these rows"));
        }
    }

    [Test]
    public async Task FormulasOnlyBehindRowsWhichCannotBeShownAreNoted()
    {
        this.runtime.SheetHeading = "### ";
        this.runtime.FormulasOfPart = """{"sheets":[{"sheet_name":"Q1 ä","first_column":"A","formulas":[],"has_hidden":true,"incomplete_row":null}],"names":[]}""";
        await this.WriteFileAsync("Mappe.ods", "### Q1 ä\nname;sum\nAda;1");

        var json = (await this.ReadAsync($$"""{"path":"{{FOLDER}}/Mappe.ods"}""")).JsonContent!;

        using (Assert.EnterMultipleScope())
        {
            Assert.That(json["formulas"], Is.Null);
            Assert.That(json["issues"]!.AsArray().Single()!.GetValue<string>(), Does.StartWith("These rows hold formulas which this tool cannot show, in the sheet 'Q1 ä'."));
        }
    }

    [Test]
    public async Task TheFormulasCountAgainstTheRoomOfTheContextWindow()
    {
        this.runtime.SheetHeading = "### ";
        await this.WriteFileAsync("Mappe.xlsx", $"### Plan\n{string.Join('\n', Enumerable.Range(1, 400).Select(row => $"{row};{row * 2}"))}");
        var formulas = string.Join(',', Enumerable.Range(1, 400).Select(row => $$"""{"column":"B","first_row":{{row}},"last_row":{{row}},"formula":"=A{{row}}*2+{{row * row}}"}"""));
        this.runtime.FormulasOfPart = $$"""{"sheets":[{"sheet_name":"Plan","first_column":"A","formulas":[{{formulas}}],"has_hidden":false,"incomplete_row":null}],"names":[]}""";
        var context = this.Context(CHAT_FOLDERS_ONLY, ConfidenceLevel.HIGH, KnownWindow(3_000));
        var room = (await this.contextWindowRoom.MeasureAsync(context, CancellationToken.None)).Tokens!.Value;

        using var arguments = JsonDocument.Parse($$"""{"path":"{{FOLDER}}/Mappe.xlsx"}""");
        var result = await this.tool.ExecuteAsync(arguments.RootElement, context);

        var json = result.JsonContent!;
        var lastRead = json["read"]![0]!["to"]!.GetValue<int>();
        using (Assert.EnterMultipleScope())
        {
            Assert.That(FakeRuntime.CountTokens(json["content"]!.GetValue<string>() + json["formulas"]!.ToJsonString(ToolExecutionResult.MODEL_CONTENT_OPTIONS)), Is.LessThanOrEqualTo(room));
            Assert.That(lastRead, Is.InRange(2, 399));
            Assert.That(json["formulas"]!["sheets"]![0]!["formulas"]!.AsArray().Last()!["cells"]!.GetValue<string>(), Is.EqualTo($"B{lastRead}"), "The formulas end with the rows they belong to.");
            Assert.That(NextOf(result)["from"], Is.EqualTo((lastRead + 1).ToString(CultureInfo.InvariantCulture)));
        }
    }

    [Test]
    public async Task AWorkbookRefusesARangeWhichNamesNoSheetOrAnUnknownOne()
    {
        this.runtime.SheetHeading = "### ";
        await this.WriteFileAsync("Mappe.xlsx", "### Q1 ä\nname;sum\n### Q2 日本\nname;sum");

        var withoutSheet = await Assert.ThrowsAsync<ArgumentException>(async () => await this.ReadAsync($$"""{"path":"{{FOLDER}}/Mappe.xlsx","from":2}"""));
        var unknownSheet = await Assert.ThrowsAsync<ArgumentException>(async () => await this.ReadAsync($$"""{"path":"{{FOLDER}}/Mappe.xlsx","sheet":"Q3"}"""));

        using (Assert.EnterMultipleScope())
        {
            Assert.That(withoutSheet!.Message, Does.Contain("needs the name of a sheet"));
            Assert.That(unknownSheet!.Message, Does.Contain("'Q1 ä'").And.Contain("'Q2 日本'"), "The model learns which sheets there are.");
        }
    }

    [Test]
    public async Task ARangeBehindTheEndNamesTheLastLine()
    {
        await this.WriteFileAsync("Kurz.txt", Lines(3));

        var exception = await Assert.ThrowsAsync<ArgumentException>(async () => await this.ReadAsync($$"""{"path":"{{FOLDER}}/Kurz.txt","from":10}"""));

        Assert.That(exception!.Message, Is.EqualTo("Argument 'from' lies behind the end of the file, whose last line is 3."));
    }

    [Test]
    public async Task AWholeResultForAWorkbookHoldsItsFieldsInOrder()
    {
        this.runtime.SheetHeading = "### ";
        this.runtime.FormulasOfPart = """{"sheets":[{"sheet_name":"Q1 ä","first_column":"A","formulas":[{"column":"B","first_row":2,"last_row":2,"formula":"=A2*Zins"}],"has_hidden":true,"incomplete_row":null}],"names":[{"name":"Zins","target":"Inputs!$B$2"}]}""";
        await this.WriteFileAsync("Mappe.xlsx", "### Q1 ä\nname;sum\nAda;1\n### Q2 日本\nname;sum\nBob;2");

        var result = await this.ReadAsync($$"""{"path":"{{FOLDER}}/Mappe.xlsx","sheet":"Q1 ä"}""");

        Assert.That(result.ToModelContent().Normalize(), Is.EqualTo("""{"path":"Projekte ä ß 日本/Mappe.xlsx","format":"xlsx","unit":"row","sheets":["Q1 ä","Q2 日本"],"read":[{"sheet":"Q1 ä","from":1,"to":2}],"content":"## Sheet 'Q1 ä'\n\n```csv\n1: name;sum\n2: Ada;1\n```","formulas":{"sheets":[{"sheet":"Q1 ä","first_column":"A","formulas":[{"cells":"B2","formula":"=A2*Zins"}]}],"names":[{"name":"Zins","refers_to":"Inputs!$B$2"}]},"has_more":true,"next":{"path":"Projekte ä ß 日本/Mappe.xlsx","sheet":"Q2 日本"},"issues":["These rows hold formulas which this tool cannot show, in the sheet 'Q1 ä'. The content holds only their results."]}"""));
    }

    [Test]
    public async Task PagesWhichCannotBeReadAndAnotherFormatAreNoted()
    {
        this.runtime.PageBreak = "\f";
        this.runtime.ErrorsOfPart =
        [
            """{"code":"EXTENSION_MISMATCH","message":"The content is a OneNote section.","page_number":null,"detected_format":"onenote"}""",
            """{"code":"PAGE_EXTRACTION_FAILED","message":"The page is damaged.","page_number":2,"detected_format":null}""",
            """{"code":"PAGE_EXTRACTION_FAILED","message":"The page is damaged.","page_number":3,"detected_format":null}"""
        ];
        await this.WriteFileAsync("Notizbuch.pdf", "Seite eins\f\f\fSeite vier\fSeite fünf");

        var result = await this.ReadAsync($$"""{"path":"{{FOLDER}}/Notizbuch.pdf","from":1,"to":4}""");

        Assert.That(result.ToModelContent().Normalize(), Is.EqualTo("""{"path":"Projekte ä ß 日本/Notizbuch.pdf","format":"onenote","unit":"page","page_count":5,"read":[{"from":1,"to":4}],"content":"## Page 1\n\nSeite eins\n\n## Page 4\n\nSeite vier","has_more":true,"next":{"path":"Projekte ä ß 日本/Notizbuch.pdf","from":5},"issues":["The pages 2, 3 could not be read and are missing in the content.","The content of the file does not match its extension. It was read as onenote."]}"""));
    }

    [Test]
    public async Task AFirstLineWhichFillsThePartIsLeftOut()
    {
        await this.WriteFileAsync("Breit.csv", $"{new string('n', 1_200)}\nAda;Köln\nBob;Bonn\nCem;Kiel");

        var result = await this.ReadAsync($$"""{"path":"{{FOLDER}}/Breit.csv","from":3,"to":3}""", new Dictionary<string, string>(CHAT_FOLDERS_ONLY) { ["maxCharactersPerRead"] = "1000" });

        using (Assert.EnterMultipleScope())
        {
            Assert.That(this.runtime.RequestedParts.Select(query => query["with_first_line"]), Is.EqualTo(new[] { "true", null }), "The part is read again without the line which left no room for it.");
            Assert.That(result.ToModelContent().Normalize(), Is.EqualTo("""{"path":"Projekte ä ß 日本/Breit.csv","format":"text","unit":"line","read":[{"from":3,"to":3}],"content":"```\n3: Bob;Bonn\n```","has_more":true,"next":{"path":"Projekte ä ß 日本/Breit.csv","from":4},"issues":["The first line of the file, which usually names the columns, did not fit into this part and was left out."]}"""));
            Assert.That(result.KnownFileContents.Single().Parts.Single(), Is.EqualTo(new KnownFilePart(new FilePosition(0, 3, 0), new FilePosition(0, 4, 0))));
        }
    }

    [Test]
    public async Task AFileWhichCannotBeReadTellsTheModelWhy()
    {
        this.runtime.PageBreak = "\f";
        this.runtime.ErrorsOfPart = ["""{"code":"PDF_ENCRYPTED","message":"/home/user/Vertrag.pdf needs a password.","page_number":null,"detected_format":null}"""];
        await this.WriteFileAsync("Vertrag.pdf", "Seite eins");

        var exception = await Assert.ThrowsAsync<FileUnreadableException>(async () => await this.ReadAsync($$"""{"path":"{{FOLDER}}/Vertrag.pdf"}"""));

        Assert.That(exception!.Message, Is.EqualTo("The file is protected by a password, so it cannot be read."), "The text of the runtime names the full path.");
    }

    private static IEnumerable<TestCaseData> FailuresOfAFile()
    {
        yield return Unreadable("The file is protected by a password, so it cannot be read.", FileExtractionErrorCode.PDF_ENCRYPTED);
        yield return Unreadable("The file is damaged, or its content does not match its type, so it cannot be read.", FileExtractionErrorCode.NOT_A_VALID_PDF, FileExtractionErrorCode.NOT_A_VALID_SPREADSHEET, FileExtractionErrorCode.NOT_A_VALID_DOCUMENT, FileExtractionErrorCode.FORMAT_DETECTION_FAILED, FileExtractionErrorCode.EXTENSION_MISMATCH);
        yield return Unreadable("The file is a program, which the tool does not read.", FileExtractionErrorCode.EXECUTABLE_REJECTED);
        yield return Unreadable("The tool cannot read files of this kind as text.", FileExtractionErrorCode.UNSUPPORTED, FileExtractionErrorCode.NOT_TEXT_CONTENT);
        yield return Unreadable("The file is too large to be read.", FileExtractionErrorCode.FILE_TOO_LARGE, FileExtractionErrorCode.PACKAGE_TOO_LARGE);
        yield return Unreadable("Another program locks the file, so it cannot be read right now.", FileExtractionErrorCode.FILE_LOCKED);
        yield return Unreadable("The file was gone by the time it was to be read.", FileExtractionErrorCode.FILE_NOT_FOUND);
        yield return Unreadable("The file cannot be read, e.g., for lack of permission.", FileExtractionErrorCode.FILE_NOT_READABLE);
        yield return Unreadable("The file holds no text which the tool can read, e.g., because its pages are scanned images.", FileExtractionErrorCode.NO_TEXT_EXTRACTED, FileExtractionErrorCode.NO_CONTENT, FileExtractionErrorCode.PAGE_EXTRACTION_FAILED);
        yield return Unreadable("A component which reading files of this kind needs is missing on this computer.", FileExtractionErrorCode.PDFIUM_UNAVAILABLE, FileExtractionErrorCode.PANDOC_UNAVAILABLE);
        yield return Unreadable("Reading the file took too long.", FileExtractionErrorCode.TIMEOUT);
        yield return Unreadable("The file could not be read.", FileExtractionErrorCode.NONE, FileExtractionErrorCode.UNKNOWN, FileExtractionErrorCode.CONTENT_SHORTENED, FileExtractionErrorCode.INTERNAL, FileExtractionErrorCode.REQUEST_FAILED, FileExtractionErrorCode.INVALID_RESPONSE, FileExtractionErrorCode.MEDIA_PROCESSING_FAILED);

        static TestCaseData Unreadable(string expectedMessage, params FileExtractionErrorCode[] codes) => new(codes, expectedMessage);
    }

    [TestCaseSource(nameof(FailuresOfAFile))]
    public void AFailureOfTheFileNeverRepeatsTheTextOfTheRuntime(FileExtractionErrorCode[] codes, string expectedMessage)
    {
        var failures = codes.Select(code => FilePartFailures.FailureOf(code, "/home/user/Datei.pdf is broken.")).ToList();

        using (Assert.EnterMultipleScope())
        {
            Assert.That(failures, Is.All.TypeOf<FileUnreadableException>());
            Assert.That(failures.Select(failure => failure.Message), Is.All.EqualTo(expectedMessage));
        }
    }

    [Test]
    public void AFailureOfTheArgumentsRepeatsTheTextOfTheRuntime()
    {
        FileExtractionErrorCode[] codes = [FileExtractionErrorCode.RANGE_OUT_OF_BOUNDS, FileExtractionErrorCode.RANGE_NOT_SUPPORTED, FileExtractionErrorCode.SHEET_NOT_FOUND, FileExtractionErrorCode.INVALID_REQUEST];

        var withText = codes.Select(code => FilePartFailures.FailureOf(code, "The workbook has no sheet 'Q3'.")).ToList();
        var withoutText = codes.Select(code => FilePartFailures.FailureOf(code, null)).ToList();

        using (Assert.EnterMultipleScope())
        {
            Assert.That(withText.Concat(withoutText), Is.All.TypeOf<ArgumentException>());
            Assert.That(withText.Select(failure => failure.Message), Is.All.EqualTo("The workbook has no sheet 'Q3'."));
            Assert.That(withoutText.Select(failure => failure.Message), Is.All.EqualTo("The arguments do not fit this file."));
            Assert.That(FilePartFailures.FailureOf(FileExtractionErrorCode.CANCELLED, "The caller cancelled reading."), Is.TypeOf<OperationCanceledException>(), "Whoever stops the answer reads no failure.");
        }
    }

    [TestCase("""{"path":"Elsewhere/Notizen.txt"}""", "must begin with the label of one of the listed folders")]
    [TestCase("""{"path":"Projekte ä ß 日本/Fehlt.txt"}""", "No file exists at")]
    [TestCase("""{"path":"Projekte ä ß 日本/Ordner"}""", "names a folder, not a file")]
    [TestCase("""{"path":"Projekte ä ß 日本/.versteckt.txt"}""", "hidden, or excluded")]
    [TestCase("""{"path":"Projekte ä ß 日本/../Notizen.txt"}""", "no path inside the folder")]
    [TestCase("""{"path":"Projekte ä ß 日本/Notizen.txt","from":5,"to":3}""", "must not lie behind")]
    [TestCase("""{"path":"Projekte ä ß 日本/Notizen.txt","from":0}""", "positive integer")]
    [TestCase("""{"path":"Projekte ä ß 日本/Notizen.txt","sheet":""}""", "must not be empty")]
    [TestCase("""{"path":"Projekte ä ß 日本/Notizen.txt","skip_characters":-1}""", "positive integer")]
    public async Task AnInvalidCallIsRefusedBeforeAnythingIsRead(string json, string expectedReason)
    {
        await this.WriteFileAsync("Notizen.txt", Lines(3));
        await this.WriteFileAsync(".versteckt.txt", Lines(3));
        Directory.CreateDirectory(Path.Combine(this.projects, "Ordner"));

        var exception = await Assert.ThrowsAsync<ArgumentException>(async () => await this.ReadAsync(json));
        var beforehand = await DescribedToolCall.RefusalOf<ArgumentException>(this.tool, json, this.DescriptionContext());

        using (Assert.EnterMultipleScope())
        {
            Assert.That(exception!.Message, Does.Contain(expectedReason));
            Assert.That(beforehand, Is.EqualTo(exception.Message), "Nobody is asked about a call which cannot run.");
            Assert.That(this.runtime.ReadFiles, Is.Empty);
        }
    }

    [Test]
    public async Task WithoutAFolderNobodyIsAskedAboutAFile()
    {
        const string JSON = $$"""{"path":"{{FOLDER}}/Notizen.txt"}""";
        await this.WriteFileAsync("Notizen.txt", Lines(3));
        using var arguments = JsonDocument.Parse(JSON);
        var chat = new ChatThread();

        var exception = await Assert.ThrowsAsync<ToolExecutionBlockedException>(async () => await this.tool.ExecuteAsync(arguments.RootElement, this.Context(CHAT_FOLDERS_ONLY, ConfidenceLevel.HIGH, chat: chat)));
        var beforehand = await DescribedToolCall.RefusalOf<ToolExecutionBlockedException>(this.tool, JSON, DescribedToolCall.Context(CHAT_FOLDERS_ONLY, chat));

        Assert.That(beforehand, Is.EqualTo(exception!.Message).And.StartsWith("None of the folders chosen in this chat can be reached right now"));
    }

    [Test]
    public async Task NobodyIsAskedAboutAnImageWhichTheToolDoesNotRead()
    {
        const string JSON = $$"""{"path":"{{FOLDER}}/Foto.png"}""";
        await this.WriteFileAsync("Foto.png", "PNG");

        var exception = await Assert.ThrowsAsync<FileUnreadableException>(async () => await this.ReadAsync(JSON));
        var beforehand = await DescribedToolCall.RefusalOf<FileUnreadableException>(this.tool, JSON, this.DescriptionContext());

        Assert.That(beforehand, Is.EqualTo(exception!.Message).And.StartsWith("The file is an image"));
    }

    [Test]
    public async Task AFileReadRestrictsTheChatAsTheSettingsSay()
    {
        await this.WriteFileAsync("Notizen.txt", Lines(3));
        var unrestricted = new Dictionary<string, string>(CHAT_FOLDERS_ONLY) { ["outboundDataRestriction"] = nameof(OutboundDataRestriction.UNRESTRICTED) };

        var restricted = await this.ReadAsync($$"""{"path":"{{FOLDER}}/Notizen.txt"}""");
        var free = await this.ReadAsync($$"""{"path":"{{FOLDER}}/Notizen.txt"}""", unrestricted);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(restricted.RequiredProviderConfidence, Is.EqualTo(ConfidenceLevel.MEDIUM), "The content is as sensitive as the minimum of the collection says.");
            Assert.That(restricted.RequiredOutboundDataRestriction, Is.EqualTo(new OutboundDataRequirement(OutboundDataRestriction.ONLY_LINKS_FROM_CHAT, OutboundDataOrigin.LOCAL_FILES, string.Empty)));
            Assert.That(free.RequiredOutboundDataRestriction, Is.EqualTo(OutboundDataRequirement.NONE));
        }
    }

    [Test]
    public async Task AFileInALocalDataSourceDemandsItsLevel()
    {
        await this.WriteFileAsync("Notizen.txt", Lines(3));
        this.settingsManager.ConfigurationData.DataSources.Add(new DataSourceLocalDirectory
        {
            Id = "secret-id",
            Name = "Geheim",
            Type = DataSourceType.LOCAL_DIRECTORY,
            Path = this.projects,
            ConfidenceLevel = ConfidenceLevel.HIGH,
            OutboundDataRestriction = OutboundDataRestriction.ONLY_CONFIGURED_SERVICES
        });

        var exception = await Assert.ThrowsAsync<ToolExecutionBlockedException>(async () => await this.ReadAsync($$"""{"path":"{{FOLDER}}/Notizen.txt"}""", providerConfidence: ConfidenceLevel.MEDIUM));
        var beforehand = await DescribedToolCall.RefusalOf<ToolExecutionBlockedException>(this.tool, $$"""{"path":"{{FOLDER}}/Notizen.txt"}""", this.DescriptionContext(ConfidenceLevel.MEDIUM));
        var nothingReadBelowTheLevel = this.runtime.ReadFiles.Count == 0;
        var result = await this.ReadAsync($$"""{"path":"{{FOLDER}}/Notizen.txt"}""", providerConfidence: ConfidenceLevel.HIGH);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(exception!.Message, Is.EqualTo("The file lies in a data source which the current AI model may not see, so AI Studio did not read it."));
            Assert.That(beforehand, Is.EqualTo(exception.Message));
            Assert.That(nothingReadBelowTheLevel, Is.True, "A provider below the level never sees a word of the file.");
            Assert.That(result.RequiredProviderConfidence, Is.EqualTo(ConfidenceLevel.HIGH));
            Assert.That(result.RequiredOutboundDataRestriction.Restriction, Is.EqualTo(OutboundDataRestriction.ONLY_CONFIGURED_SERVICES), "The stricter level of the data source wins.");
        }
    }

    [Test]
    public async Task TheRoomOfTheContextWindowBoundsThePart()
    {
        await this.WriteFileAsync("Groß.txt", string.Join('\n', Enumerable.Range(1, 600).Select(number => $"{number:D4} {new string('x', 55)}")));
        var context = this.Context(CHAT_FOLDERS_ONLY, ConfidenceLevel.HIGH, KnownWindow(4_000));
        var room = (await this.contextWindowRoom.MeasureAsync(context, CancellationToken.None)).Tokens!.Value;

        using var arguments = JsonDocument.Parse($$"""{"path":"{{FOLDER}}/Groß.txt"}""");
        var result = await this.tool.ExecuteAsync(arguments.RootElement, context);

        var json = result.JsonContent!;
        var lastRead = json["read"]![0]!["to"]!.GetValue<int>();
        using (Assert.EnterMultipleScope())
        {
            Assert.That(this.runtime.RequestedCharacterLimits.Single(), Is.EqualTo(room * 8), "The runtime reads no more than the room could take.");
            Assert.That(FakeRuntime.CountTokens(json["content"]!.GetValue<string>()), Is.LessThanOrEqualTo(room), "The part fits into the room.");
            Assert.That(lastRead, Is.InRange(2, 599));
            Assert.That(NextOf(result), Is.EqualTo(new Dictionary<string, string> { ["path"] = $"{FOLDER}/Groß.txt", ["from"] = (lastRead + 1).ToString(CultureInfo.InvariantCulture) }), "The part keeps whole lines and goes on at the first one left out.");
        }
    }

    [Test]
    public async Task WithoutRoomNothingIsRead()
    {
        await this.WriteFileAsync("Notizen.txt", Lines(3));
        var question = new ContentText { Text = new string('q', 8_000) };
        var chat = new ChatThread { Folders = [ChatFolders.Read(this.projects)], Blocks = [new ContentBlock { ContentType = ContentType.TEXT, Role = ChatRole.USER, Content = question }] };
        var context = this.Context(CHAT_FOLDERS_ONLY, ConfidenceLevel.HIGH, KnownWindow(1_000), chat);

        using var arguments = JsonDocument.Parse($$"""{"path":"{{FOLDER}}/Notizen.txt"}""");
        var exception = await Assert.ThrowsAsync<ToolExecutionBlockedException>(async () => await this.tool.ExecuteAsync(arguments.RootElement, context));

        using (Assert.EnterMultipleScope())
        {
            Assert.That(exception!.Message, Does.StartWith("The context window of the current AI model is nearly full"));
            Assert.That(this.runtime.ReadFiles, Is.Empty);
        }
    }

    [TestCase("""{"path":"Projekte ä ß 日本/Bericht.pdf"}""", "The AI wants to read the file '{0}'.", "Bericht.pdf")]
    [TestCase("""{"path":"Projekte ä ß 日本/Bericht.pdf","from":10,"to":12}""", "The AI wants to read pages {0} to {1} of the file '{2}'.", "Bericht.pdf")]
    [TestCase("""{"path":"Projekte ä ß 日本/Bericht.pdf","from":10}""", "The AI wants to read the file '{1}' from page {0} on.", "Bericht.pdf")]
    [TestCase("""{"path":"Projekte ä ß 日本/Folien.pptx","from":4,"to":4}""", "The AI wants to read slide {0} of the file '{1}'.", "Folien.pptx")]
    [TestCase("""{"path":"Projekte ä ß 日本/Mappe.xlsx","sheet":"Q1","from":2,"to":40}""", "The AI wants to read rows {0} to {1} of the sheet '{2}' in the file '{3}'.", "Mappe.xlsx")]
    [TestCase("""{"path":"Projekte ä ß 日本/Mappe.xlsx","sheet":"Q1"}""", "The AI wants to read the sheet '{0}' of the file '{1}'.", "Mappe.xlsx")]
    [TestCase("""{"path":"Projekte ä ß 日本/Daten.csv","to":50}""", "The AI wants to read lines {0} to {1} of the file '{2}'.", "Daten.csv")]
    public async Task TheUserConfirmsTheFullPathAndThePart(string json, string expectedSentence, string fileName)
    {
        var path = await this.WriteFileAsync(fileName, Lines(3));
        using var arguments = JsonDocument.Parse(json);

        var description = await this.tool.DescribeCallAsync(arguments.RootElement, this.DescriptionContext());

        using (Assert.EnterMultipleScope())
        {
            Assert.That(description!.Sentences.Select(sentence => sentence.Template), Is.EqualTo(new[] { expectedSentence }));
            Assert.That(description.Sentences[0].Values[^1].Items, Is.EqualTo(new[] { path }), "The user sees the full path, which the model never learns.");
        }
    }

    [Test]
    public async Task TheUserLearnsThatACallGoesOnBehindCharactersReceived()
    {
        await this.WriteFileAsync("Notizen.txt", Lines(3));
        using var arguments = JsonDocument.Parse($$"""{"path":"{{FOLDER}}/Notizen.txt","from":2,"skip_characters":1500}""");

        var description = await this.tool.DescribeCallAsync(arguments.RootElement, this.DescriptionContext());

        using (Assert.EnterMultipleScope())
        {
            Assert.That(description!.Sentences.Select(sentence => sentence.Template), Is.EqualTo(new[] { "The AI wants to read the file '{1}' from line {0} on.", "It starts behind the first {0} characters of this part." }));
            Assert.That(description.Sentences[1].Values[0].Items, Is.EqualTo(new[] { 1500.ToString("N0", AIStudio.Tools.PluginSystem.I18N.I.Culture) }));
        }
    }

    [Test]
    public void TheModelLearnsTheFoldersByTheirLabels()
    {
        var roots = FilesRoots.Resolve(CHAT_FOLDERS_ONLY, new ChatThread { Folders = [ChatFolders.Read(this.projects)] }, this.testRoot);

        var function = FilesToolReading.DescribeFolders(this.tool.GetDefinition().Function, roots.Roots);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(function.DescriptionForLLM, Does.Contain($"- {FOLDER}"));
            Assert.That(function.DescriptionForLLM, Does.Not.Contain(this.testRoot), "The model never learns where the folders lie.");
        }
    }

    private static string Lines(int count) => string.Join('\n', Enumerable.Range(1, count).Select(number => $"Zeile {number} ä ß 日本"));

    private static Dictionary<string, string> NextOf(ToolExecutionResult result) => result.JsonContent!["next"]!.AsObject().ToDictionary(property => property.Key, property => property.Value!.ToString().Normalize());

    private static AIStudio.Settings.Provider KnownWindow(int contextWindowTokens) => AIStudio.Settings.Provider.NONE with
    {
        UsedLLMProvider = LLMProviders.SELF_HOSTED,
        IsSelfHosted = true,
        Model = CHAT_MODEL,
        CapabilityOverrides = new ProviderCapabilityOverrides { ContextWindowTokens = contextWindowTokens }
    };

    private async Task<string> WriteFileAsync(string name, string content)
    {
        var path = Path.Combine(this.projects, name);
        await File.WriteAllTextAsync(path, content);
        return path;
    }

    [Test]
    public async Task AFileInTheFolderForNewFilesIsReadWhileTheRequestMayWriteIntoIt()
    {
        var writeFolder = Directory.CreateDirectory(Path.Combine(this.testRoot, "Ablage")).FullName;
        await File.WriteAllTextAsync(Path.Combine(writeFolder, "Umsatz.txt"), "Berlin: 1.200 €");
        this.settingsManager.ConfigurationData.Tools.Settings[FilesToolSettingsFields.OWNER_ID] = new(CHAT_FOLDERS_ONLY) { [FileWritingSettings.WRITE_FOLDER_SETTING] = writeFolder };
        var toolSettingsService = new ToolSettingsService(this.settingsManager, this.rustService, NullLogger<ToolSettingsService>.Instance);
        var guardService = this.serviceProvider.GetRequiredService<PromptInjectionGuardService>();
        var readFile = new ReadFileTool(toolSettingsService, new DefaultWriteFolder(null, LinuxPackageType.NOT_APPLICABLE), this.rustService, null!, this.contextWindowRoom, guardService, NullLogger<ReadFileTool>.Instance);
        var writeFile = new WriteFileTool(null!, null!, NullLogger<WriteFileTool>.Instance).GetDefinition();
        var arguments = DescribedToolCall.Arguments("""{"path":"Ablage/Umsatz.txt"}""");

        var result = await readFile.ExecuteAsync(arguments, this.Context(CHAT_FOLDERS_ONLY, ConfidenceLevel.HIGH, offeredTools: [writeFile]));

        using (Assert.EnterMultipleScope())
        {
            Assert.That(result.JsonContent!["content"]!.GetValue<string>(), Does.Contain("Berlin: 1.200 €"), "The user asks about the file which the AI just wrote.");
            Assert.That(async () => await readFile.ExecuteAsync(arguments, this.Context(CHAT_FOLDERS_ONLY, ConfidenceLevel.HIGH)), Throws.ArgumentException, "Without a tool which writes, only the folders for reading count.");
        }
    }

    private async Task<ToolExecutionResult> ReadAsync(string json, IReadOnlyDictionary<string, string>? settingsValues = null, ConfidenceLevel providerConfidence = ConfidenceLevel.HIGH)
    {
        using var arguments = JsonDocument.Parse(json);
        return await this.tool.ExecuteAsync(arguments.RootElement, this.Context(settingsValues ?? CHAT_FOLDERS_ONLY, providerConfidence));
    }

    private ToolExecutionContext Context(IReadOnlyDictionary<string, string> settingsValues, ConfidenceLevel providerConfidence, AIStudio.Settings.Provider? provider = null, ChatThread? chat = null, IReadOnlyList<ToolDefinition>? offeredTools = null) => new()
    {
        Definition = this.tool.GetDefinition(),
        ChatThread = chat ?? new ChatThread { Folders = [ChatFolders.Read(this.projects)] },
        Provider = new NoProvider(),
        ProviderSettings = provider ?? AIStudio.Settings.Provider.NONE,
        SettingsManager = this.settingsManager,
        SettingsValues = settingsValues,
        MinimumProviderConfidence = ConfidenceLevel.MEDIUM,
        ProviderConfidence = providerConfidence,
        OfferedToolDefinitions = offeredTools ?? []
    };

    private ToolCallDescriptionContext DescriptionContext(ConfidenceLevel providerConfidence = ConfidenceLevel.HIGH) => DescribedToolCall.Context(CHAT_FOLDERS_ONLY, new ChatThread { Folders = [ChatFolders.Read(this.projects)] }, providerConfidence, this.settingsManager);
}