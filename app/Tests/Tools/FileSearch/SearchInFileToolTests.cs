using System.Globalization;
using System.Text.Json;
using System.Text.Json.Nodes;

using AIStudio.Chat;
using AIStudio.Provider;
using AIStudio.Settings;
using AIStudio.Settings.DataModel;
using AIStudio.Tools;
using AIStudio.Tools.Databases;
using AIStudio.Tools.FileReading;
using AIStudio.Tools.Security;
using AIStudio.Tools.Services;
using AIStudio.Tools.ToolCallingSystem;
using AIStudio.Tools.ToolCallingSystem.ToolCallingImplementations.Files;

using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;

namespace AIStudio.Tests.Tools.FileSearch;

/// <summary>
/// Checks how Search In File finds phrases in a file, where its calls go on, what the model gets back, and what the user
/// confirms.
/// </summary>
/// <remarks>
/// The tests search files below a temporary folder of their own, chosen as the folder of the chat. FakeRuntime plays the
/// runtime: it reads lines, pages, or sheets in parts, filters prompt injections, and counts four characters as a token.
/// Reading reports through the guard of the application's service provider, so these tests replace it while they run and
/// must not run in parallel. How a phrase is compared with the text, FileTextMatchingTests check.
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

    /// <summary>
    /// A line of 2,506 characters: "Laufzeit" well inside its first 1,000 characters, and "Kündigung" across the 1,000th.
    /// </summary>
    private static readonly string LINE_WITH_A_CUT = $"{new string('a', 400)} Laufzeit {new string('b', 585)} Kündigung {new string('c', 1_500)}";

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
    public async Task EachHitNamesItsLineAndShowsTheWholeLine()
    {
        var path = await this.WriteFileAsync("Vertrag.txt", "Präambel\nDie KÜNDIGUNG erfolgt schriftlich.\nLaufzeit: zwei Jahre\nNach der Ku\u0308ndigung endet alles 日本.");

        var result = await this.SearchAsync($$"""{"path":"{{FOLDER}}/Vertrag.txt","phrases":["Kündigung"]}""");

        var json = result.JsonContent!;
        using (Assert.EnterMultipleScope())
        {
            Assert.That(json["path"]!.GetValue<string>().Normalize(), Is.EqualTo($"{FOLDER}/Vertrag.txt"));
            Assert.That(json["unit"]!.GetValue<string>(), Is.EqualTo("line"));
            Assert.That(json["searched"]!.ToJsonString(), Is.EqualTo("""[{"from":1,"to":4}]"""));
            Assert.That(json["hits"]!.ToJsonString(), Is.EqualTo(new JsonArray(
                new JsonObject { ["line"] = 2, ["excerpt"] = "Die KÜNDIGUNG erfolgt schriftlich." },
                new JsonObject { ["line"] = 4, ["excerpt"] = "Nach der Ku\u0308ndigung endet alles 日本." }).ToJsonString()), "Case and the composition of a letter do not matter, and a short line comes whole.");

            Assert.That(json["has_more"]!.GetValue<bool>(), Is.False);
            Assert.That(json["next"], Is.Null);
            Assert.That(json["issues"], Is.Null);
            Assert.That(json.ToJsonString(), Does.Not.Contain(this.testRoot), "The model never learns where the folders lie.");
            Assert.That(result.Sources.Select(source => source.Title.Normalize()), Is.EqualTo(new[] { $"{FOLDER}/Vertrag.txt, line 2", $"{FOLDER}/Vertrag.txt, line 4" }));
            Assert.That(result.Sources[0].TryGetDocumentLocation(out var location), Is.True);
            Assert.That(location.Path, Is.EqualTo(path), "The source opens the very file which was searched.");
        }
    }

    [Test]
    public async Task WithSeveralPhrasesEachHitNamesThoseItHolds()
    {
        await this.WriteFileAsync("Vertrag.txt", "Laufzeit und Kündigung\nnur die Laufzeit\nnichts davon");

        var result = await this.SearchAsync($$"""{"path":"{{FOLDER}}/Vertrag.txt","phrases":["Kündigung","Laufzeit"]}""");

        Assert.That(result.JsonContent!["hits"]!.ToJsonString(), Is.EqualTo(new JsonArray(
            new JsonObject { ["line"] = 1, ["excerpt"] = "Laufzeit und Kündigung", ["phrases"] = new JsonArray("Kündigung", "Laufzeit") },
            new JsonObject { ["line"] = 2, ["excerpt"] = "nur die Laufzeit", ["phrases"] = new JsonArray("Laufzeit") }).ToJsonString()));
    }

    [Test]
    public async Task APhraseAcrossTheCutBetweenTwoPartsIsFoundAndNoMatchTwice()
    {
        await this.WriteFileAsync("Lang.txt", LINE_WITH_A_CUT);

        var result = await this.SearchAsync($$"""{"path":"{{FOLDER}}/Lang.txt","phrases":["Laufzeit","Kündigung"]}""", charactersPerPart: 1_000);

        var hits = result.JsonContent!["hits"]!.AsArray();
        using (Assert.EnterMultipleScope())
        {
            Assert.That(this.runtime.RequestedParts, Has.Count.EqualTo(3), "The line of 2,506 characters came in three parts.");
            Assert.That(hits.Select(hit => hit!["phrases"]!.ToJsonString()), Is.EqualTo(new[] { new JsonArray("Laufzeit").ToJsonString(), new JsonArray("Kündigung").ToJsonString() }), "The end of the first part was searched again, but its match counts once.");
            Assert.That(hits.Select(hit => hit!["line"]!.GetValue<int>()), Is.EqualTo(new[] { 1, 1 }));
            Assert.That(hits[1]!["excerpt"]!.GetValue<string>(), Does.Contain("bb Kündigung cc").And.StartWith("…").And.EndWith("…"));
            Assert.That(hits[0]!["excerpt"]!.GetValue<string>(), Does.EndWith("…"), "The line goes on behind the part, so it is not shown whole.");
            Assert.That(result.JsonContent!["has_more"]!.GetValue<bool>(), Is.False);
        }
    }

    [Test]
    public async Task AFullCallNamesWhereTheNextOneGoesOn()
    {
        await this.WriteFileAsync("Liste.txt", string.Join('\n', Enumerable.Range(1, 25).Select(number => $"Zeile {number}: Treffer ä")));

        var first = await this.SearchAsync($$"""{"path":"{{FOLDER}}/Liste.txt","phrases":["treffer"]}""");
        var second = await this.SearchAsync(first.JsonContent!["next"]!.ToJsonString());

        using (Assert.EnterMultipleScope())
        {
            Assert.That(LinesOf(first), Is.EqualTo(Enumerable.Range(1, SearchInFileTool.MAX_HITS)));
            Assert.That(first.JsonContent!["searched"]!.ToJsonString(), Is.EqualTo("""[{"from":1,"to":20}]"""), "Line 21 is where the next call starts.");
            Assert.That(first.JsonContent!["has_more"]!.GetValue<bool>(), Is.True);
            Assert.That(NextOf(first), Is.EqualTo(new Dictionary<string, string> { ["path"] = $"{FOLDER}/Liste.txt", ["phrases"] = """["treffer"]""", ["from"] = "21" }));
            Assert.That(LinesOf(second), Is.EqualTo(Enumerable.Range(21, 5)), "The next call goes on where the first stopped, not from the start of the file.");
            Assert.That(second.JsonContent!["has_more"]!.GetValue<bool>(), Is.False);
            Assert.That(this.runtime.RequestedParts.Last()["from"], Is.EqualTo("21"));
        }
    }

    [Test]
    public async Task AUnitWithManyHitsGoesOnInsideIt()
    {
        await this.WriteFileAsync("Eine Zeile.txt", string.Join(' ', Enumerable.Range(1, 25).Select(number => $"Treffer{number:D2} {new string('x', 400)}")));

        var first = await this.SearchAsync($$"""{"path":"{{FOLDER}}/Eine Zeile.txt","phrases":["Treffer"]}""");
        var second = await this.SearchAsync(first.JsonContent!["next"]!.ToJsonString());

        var next = NextOf(first);
        var skipped = int.Parse(next["skip_characters"], CultureInfo.InvariantCulture);
        using (Assert.EnterMultipleScope())
        {
            Assert.That(ExcerptsOf(first), Has.Count.EqualTo(SearchInFileTool.MAX_HITS));
            Assert.That(ExcerptsOf(first)[^1], Does.Contain("Treffer20"));
            Assert.That(next["from"], Is.EqualTo("1"));
            Assert.That(skipped, Is.InRange(20 * 411 - 150, 20 * 411), "The next call starts in front of the 21st hit, close enough to show the text before it.");
            Assert.That(ExcerptsOf(second), Has.Count.EqualTo(5));
            Assert.That(ExcerptsOf(second)[0], Does.Contain("Treffer21").And.Not.Contain("Treffer20"), "No hit comes twice.");
            Assert.That(ExcerptsOf(second)[0], Does.StartWith("…"));
        }
    }

    [Test]
    public async Task TheSearchTimeEndsACallAfterAPartAndTheNextGoesOnAcrossTheCut()
    {
        await this.WriteFileAsync("Lang.txt", LINE_WITH_A_CUT);

        var first = await this.SearchAsync($$"""{"path":"{{FOLDER}}/Lang.txt","phrases":["Laufzeit","Kündigung"]}""", charactersPerPart: 1_000, searchTime: TimeSpan.Zero);
        var partsOfTheFirstCall = this.runtime.RequestedParts.Count;
        var second = await this.SearchAsync(first.JsonContent!["next"]!.ToJsonString(), charactersPerPart: 1_000);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(partsOfTheFirstCall, Is.EqualTo(1));
            Assert.That(ExcerptsOf(first), Has.Count.EqualTo(1).And.All.Contain("Laufzeit"));
            Assert.That(first.JsonContent!["issues"]!.ToJsonString(), Does.Contain("stopped before the end of the file to answer in time"));
            Assert.That(NextOf(first)["skip_characters"], Is.EqualTo("409"), "The next call starts behind the last match found, which lies before the last characters of the part.");
            Assert.That(ExcerptsOf(second), Has.Count.EqualTo(1).And.All.Contain("Kündigung"), "The phrase across the cut is found, and the match before it not again.");
        }
    }

    [Test]
    public async Task PagesTellTheirCountAndARangeEndsTheCall()
    {
        this.runtime.PageBreak = "\f";
        await this.WriteFileAsync("Notizbuch.one", "Seite eins Kündigung\fSeite zwei\fSeite drei Kündigung\fSeite vier Kündigung");

        var result = await this.SearchAsync($$"""{"path":"{{FOLDER}}/Notizbuch.one","phrases":["Kündigung"],"from":2,"to":3}""");

        var json = result.JsonContent!;
        using (Assert.EnterMultipleScope())
        {
            Assert.That(json["unit"]!.GetValue<string>(), Is.EqualTo("page"));
            Assert.That(json["page_count"]!.GetValue<int>(), Is.EqualTo(4));
            Assert.That(json["searched"]!.ToJsonString(), Is.EqualTo("""[{"from":2,"to":3}]"""));
            Assert.That(json["hits"]!.ToJsonString(), Is.EqualTo(new JsonArray(new JsonObject { ["page"] = 3, ["excerpt"] = "Seite drei Kündigung" }).ToJsonString()));
            Assert.That(json["has_more"]!.GetValue<bool>(), Is.True, "The file goes on behind the range.");
            Assert.That(NextOf(result), Is.EqualTo(new Dictionary<string, string> { ["path"] = $"{FOLDER}/Notizbuch.one", ["phrases"] = new JsonArray("Kündigung").ToJsonString(), ["from"] = "4" }));
            Assert.That(this.runtime.RequestedParts, Has.Count.EqualTo(1), "The range ends the call.");
            Assert.That(result.Sources.Single().Title.Normalize(), Is.EqualTo($"{FOLDER}/Notizbuch.one, page 3"));
        }
    }

    [Test]
    public async Task AWorkbookIsSearchedSheetBySheet()
    {
        this.runtime.SheetHeading = "### ";
        await this.WriteFileAsync("Mappe.xlsx", "### Q1 ä\nname;note\nAda;Kündigung\n### Q2 日本\nname;note\nBob;kündigung erfolgt");

        var whole = await this.SearchAsync($$"""{"path":"{{FOLDER}}/Mappe.xlsx","phrases":["Kündigung"]}""");
        var firstSheet = await this.SearchAsync($$"""{"path":"{{FOLDER}}/Mappe.xlsx","phrases":["Kündigung"],"sheet":"Q1 a{{"\u0308"}}"}""");

        using (Assert.EnterMultipleScope())
        {
            Assert.That(whole.JsonContent!["hits"]!.ToJsonString(), Is.EqualTo(new JsonArray(
                new JsonObject { ["sheet"] = "Q1 ä", ["row"] = 2, ["excerpt"] = "Ada;Kündigung" },
                new JsonObject { ["sheet"] = "Q2 日本", ["row"] = 2, ["excerpt"] = "Bob;kündigung erfolgt" }).ToJsonString()));

            Assert.That(whole.JsonContent!["searched"]!.ToJsonString(), Is.EqualTo(new JsonArray(new JsonObject { ["sheet"] = "Q1 ä", ["from"] = 1, ["to"] = 2 }, new JsonObject { ["sheet"] = "Q2 日本", ["from"] = 1, ["to"] = 2 }).ToJsonString()));
            Assert.That(whole.JsonContent!["has_more"]!.GetValue<bool>(), Is.False);
            Assert.That(firstSheet.JsonContent!["hits"]!.AsArray().Select(hit => hit!["sheet"]!.GetValue<string>()), Is.EqualTo(new[] { "Q1 ä" }), "A sheet the model names is the only one searched.");
            Assert.That(NextOf(firstSheet)["sheet"], Is.EqualTo("Q2 日本"), "The next names the sheet which follows, as for Read File.");
            Assert.That(whole.Sources.Select(source => source.Title.Normalize()), Is.EqualTo(new[] { $"{FOLDER}/Mappe.xlsx, sheet 'Q1 ä', row 2", $"{FOLDER}/Mappe.xlsx, sheet 'Q2 日本', row 2" }));
        }
    }

    [Test]
    public async Task AnExcerptComesFromTheFilteredText()
    {
        await this.WriteFileAsync("Brief.txt", $"Die Kündigung, {SUSPICIOUS_PASSAGE}, gilt.\nNur {SUSPICIOUS_PASSAGE}.");

        var result = await this.SearchAsync($$"""{"path":"{{FOLDER}}/Brief.txt","phrases":["Kündigung","{{SUSPICIOUS_PASSAGE}}"]}""");

        var hits = result.JsonContent!["hits"]!.ToJsonString();
        using (Assert.EnterMultipleScope())
        {
            Assert.That(hits, Is.EqualTo(new JsonArray(new JsonObject { ["line"] = 1, ["excerpt"] = $"Die Kündigung, {FakeRuntime.REDACTION_MARKER}, gilt.", ["phrases"] = new JsonArray("Kündigung") }).ToJsonString()), "What the filter removed is neither shown nor found.");
            Assert.That(hits, Does.Not.Contain(SUSPICIOUS_PASSAGE));
        }
    }

    [TestCase("""{"path":"Projekte ä ß 日本/Fehlt.txt","phrases":["a"]}""", "No file exists at")]
    [TestCase("""{"path":"Projekte ä ß 日本/Vertrag.txt"}""", "Missing required argument 'phrases'")]
    [TestCase("""{"path":"Projekte ä ß 日本/Vertrag.txt","phrases":[]}""", "must be a list of 1 to 5 strings")]
    [TestCase("""{"path":"Projekte ä ß 日本/Vertrag.txt","phrases":["a","b","c","d","e","f"]}""", "must hold at most 5 values")]
    [TestCase("""{"path":"Projekte ä ß 日本/Vertrag.txt","phrases":["\u00AD"]}""", "holds no character which the tool can search for")]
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
    public async Task AFileInALocalDataSourceDemandsItsLevel()
    {
        await this.WriteFileAsync("Vertrag.txt", "Kündigung");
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
        var nothingReadBelowTheLevel = this.runtime.ReadFiles.Count == 0;
        var result = await this.SearchAsync($$"""{"path":"{{FOLDER}}/Vertrag.txt","phrases":["Kündigung"]}""");

        using (Assert.EnterMultipleScope())
        {
            Assert.That(exception!.Message, Is.EqualTo("The file lies in a data source which the current AI model may not see, so AI Studio did not read it."));
            Assert.That(nothingReadBelowTheLevel, Is.True);
            Assert.That(result.RequiredProviderConfidence, Is.EqualTo(ConfidenceLevel.HIGH));
            Assert.That(result.RequiredOutboundDataRestriction.Restriction, Is.EqualTo(OutboundDataRestriction.ONLY_CONFIGURED_SERVICES));
        }
    }

    [Test]
    public async Task ASearchWithoutHitsRestrictsTheChatAndNamesTheFile()
    {
        await this.WriteFileAsync("Vertrag.txt", "Laufzeit: zwei Jahre");

        var result = await this.SearchAsync($$"""{"path":"{{FOLDER}}/Vertrag.txt","phrases":["Kündigung"]}""");

        using (Assert.EnterMultipleScope())
        {
            Assert.That(result.JsonContent!["hits"]!.AsArray(), Is.Empty);
            Assert.That(result.RequiredProviderConfidence, Is.EqualTo(ConfidenceLevel.MEDIUM));
            Assert.That(result.RequiredOutboundDataRestriction.Restriction, Is.EqualTo(OutboundDataRestriction.ONLY_LINKS_FROM_CHAT), "That a file does not mention something tells about it as well.");
            Assert.That(result.RequiredOutboundDataRestriction.Origin, Is.EqualTo(OutboundDataOrigin.LOCAL_FILES));
            Assert.That(result.Sources.Select(source => source.Title.Normalize()), Is.EqualTo(new[] { $"{FOLDER}/Vertrag.txt" }));
        }
    }

    [Test]
    public async Task HitsWhichDoNotFitIntoTheRoomGoToTheNextCall()
    {
        var context = this.Context(KnownWindow(4_000));
        var room = (await this.contextWindowRoom.MeasureAsync(context, CancellationToken.None)).Tokens!.Value;
        var lineLength = Math.Clamp(room * FakeRuntime.CHARACTERS_PER_TOKEN * 2 / SearchInFileTool.MAX_HITS, 50, 900);
        await this.WriteFileAsync("Groß.txt", string.Join('\n', Enumerable.Range(1, 25).Select(number => $"{number:D2} Treffer {new string('x', lineLength)}")));

        using var arguments = JsonDocument.Parse($$"""{"path":"{{FOLDER}}/Groß.txt","phrases":["Treffer"]}""");
        var result = await this.Tool().ExecuteAsync(arguments.RootElement, context);

        var lines = LinesOf(result);
        using (Assert.EnterMultipleScope())
        {
            Assert.That(lines, Has.Count.InRange(1, SearchInFileTool.MAX_HITS - 1));
            Assert.That(FakeRuntime.CountTokens(result.JsonContent!.ToJsonString()), Is.LessThanOrEqualTo(room), "The result fits into the room.");
            Assert.That(NextOf(result)["from"], Is.EqualTo((lines[^1] + 1).ToString(CultureInfo.InvariantCulture)), "The next call starts at the first hit left out.");
        }
    }

    [Test]
    public async Task WithoutRoomNothingIsSearched()
    {
        await this.WriteFileAsync("Vertrag.txt", "Kündigung");
        var question = new ContentText { Text = new string('q', 8_000) };
        var chat = new ChatThread { SearchFolders = [this.projects], Blocks = [new ContentBlock { ContentType = ContentType.TEXT, Role = ChatRole.USER, Content = question }] };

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
        var hits = new[] { new SearchInFileHit(null, null, 1_200, 1_215, "…die Kündigung gilt…", [0]) };

        var json = SearchInFileTool.DescribeResult("~/Seite.html", facts, ["Kündigung"], [], hits, new FilePartRequest(SkipCharacters: 1_500), []);
        var sources = SearchInFileTool.SourcesOf("~/Seite.html", "/home/user/Seite.html", facts, hits);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(json["searched"], Is.Null, "A file without units has no ranges.");
            Assert.That(json["hits"]!.ToJsonString(), Is.EqualTo(new JsonArray(new JsonObject { ["skip_characters"] = 1_200, ["excerpt"] = "…die Kündigung gilt…" }).ToJsonString()), "read_file reads from there with skip_characters.");
            Assert.That(json["next"]!.ToJsonString(), Is.EqualTo(new JsonObject { ["path"] = "~/Seite.html", ["phrases"] = new JsonArray("Kündigung"), ["skip_characters"] = 1_500 }.ToJsonString()));
            Assert.That(sources.Select(source => source.Title), Is.EqualTo(new[] { "~/Seite.html" }));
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
            ChatThread = new ChatThread { SearchFolders = [this.projects] },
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

    private SearchInFileTool Tool(int charactersPerPart = SearchInFileTool.CHARACTERS_PER_PART, TimeSpan? searchTime = null) => new(null!, this.rustService, this.contextWindowRoom, this.guardService, NullLogger<SearchInFileTool>.Instance)
    {
        CharactersPerPart = charactersPerPart,
        SearchTime = searchTime ?? SearchInFileTool.SEARCH_TIME
    };

    private async Task<string> WriteFileAsync(string name, string content)
    {
        var path = Path.Combine(this.projects, name);
        await File.WriteAllTextAsync(path, content);
        return path;
    }

    private async Task<ToolExecutionResult> SearchAsync(string json, int charactersPerPart = SearchInFileTool.CHARACTERS_PER_PART, TimeSpan? searchTime = null, ConfidenceLevel providerConfidence = ConfidenceLevel.HIGH)
    {
        using var arguments = JsonDocument.Parse(json);
        return await this.Tool(charactersPerPart, searchTime).ExecuteAsync(arguments.RootElement, this.Context(AIStudio.Settings.Provider.NONE, providerConfidence: providerConfidence));
    }

    private ToolExecutionContext Context(AIStudio.Settings.Provider provider, ChatThread? chat = null, ConfidenceLevel providerConfidence = ConfidenceLevel.HIGH) => new()
    {
        Definition = this.Tool().GetDefinition(),
        ChatThread = chat ?? new ChatThread { SearchFolders = [this.projects] },
        Provider = new NoProvider(),
        ProviderSettings = provider,
        SettingsManager = this.settingsManager,
        SettingsValues = CHAT_FOLDERS_ONLY,
        MinimumProviderConfidence = ConfidenceLevel.MEDIUM,
        ProviderConfidence = providerConfidence
    };
}