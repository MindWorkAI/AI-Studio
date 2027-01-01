using AIStudio.Chat;
using AIStudio.Provider;
using AIStudio.Settings.DataModel;
using AIStudio.Tests.Tools.FileParts;
using AIStudio.Tools;
using AIStudio.Tools.RAG;
using AIStudio.Tools.Security;
using AIStudio.Tools.ToolCallingSystem;
using AIStudio.Tools.ToolCallingSystem.ToolCallingImplementations.ScientificLiterature;

using static AIStudio.Tests.Tools.ToolCalling.DescribedToolCall;

namespace AIStudio.Tests.Tools.ToolCalling.ScientificLiterature;

/// <summary>
/// Checks what reading a paper tells the user, the model, and the sources of the answer.
/// </summary>
[TestFixture]
[NonParallelizable]
public sealed class ReadPaperToolTests
{
    private const string LICENSE = "https://creativecommons.org/licenses/by/4.0/";

    /// <summary>
    /// How far a part may go beyond its limit, since the runtime sends whole blocks of lines.
    /// </summary>
    private const int BLOCK_CHARACTERS = 1_200;

    private const string TEXT = """
                                Vorwort ä ß 日本
                                ## 1 Introduction

                                Models which remember a title $x_1$ make mistakes.
                                They read nothing.

                                ## 2 Method
                                ### 2.1 Größen
                                The score is $s$.
                                ## 3 Results
                                It works.
                                """;

    private DownloadedFiles files = null!;
    private string folder = null!;
    private FakePaperProvider provider = null!;

    [SetUp]
    public void Prepare()
    {
        this.files = new DownloadedFiles();
        this.folder = Directory.CreateTempSubdirectory("read-paper-").FullName;
        this.provider = new FakePaperProvider(this.folder) { Text = Unix(TEXT), License = LICENSE };
    }

    [TearDown]
    public void RestoreApplicationState()
    {
        this.files.Dispose();
        Directory.Delete(this.folder, true);
    }

    [Test]
    public void TheToolExistsOnlyWithItsPreview()
    {
        var tool = this.CreateTool();
        var isAvailableBefore = tool.IsAvailable;
        this.files.SettingsManager.ConfigurationData.App.EnabledPreviewFeatures.Add(PreviewFeatures.PRE_SCIENTIFIC_LITERATURE_2027);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(isAvailableBefore, Is.False);
            Assert.That(tool.IsAvailable, Is.True);
        }
    }

    [TestCase("""{"id":"paperbase:42v2"}""", "The AI wants to read a paper from [PaperBase]: [https://paperbase.example.org/abs/42v2].")]
    [TestCase("""{"id":"https://paperbase.example.org/abs/42","from":1,"phrases":null}""", "The AI wants to read a paper from [PaperBase]: [https://paperbase.example.org/abs/42].")]
    [TestCase("""{"id":"https://paperbase.example.org/pdf/42v2"}""", "The AI wants to read a paper from [PaperBase]: [https://paperbase.example.org/pdf/42v2].", Description = "Whoever gave the address of the PDF file sees that one.")]
    [TestCase("""{"id":"paperbase:42v2","from":120}""", "The AI wants to read a paper from [PaperBase]: [https://paperbase.example.org/abs/42v2]. It does not start at the beginning of the paper, but at a later place.")]
    [TestCase("""{"id":"paperbase:42v2","phrases":["score","Größe"]}""", "The AI wants to search a paper from [PaperBase], [https://paperbase.example.org/abs/42v2], for: [score], [Größe].")]
    public async Task TheConfirmationNamesThePaper(string arguments, string expected) => Assert.That(Show(await this.CreateTool().DescribeCallAsync(Arguments(arguments), Context())), Is.EqualTo(expected));

    [Test]
    public async Task AnInvalidCallIsRefusedBeforeAnybodyIsAsked()
    {
        var tool = this.CreateTool();
        var switchedOff = Context(new Dictionary<string, string> { ["paperbase.enabled"] = "OFF" });

        using (Assert.EnterMultipleScope())
        {
            Assert.That(await RefusalBeforehandAndInTheRun<ArgumentException>(tool, """{"id":"https://example.org/paper.pdf"}""", Context()), Does.Contain("must be the ID of a paper as search_literature returns it"));
            Assert.That(await RefusalBeforehandAndInTheRun<ArgumentException>(tool, """{"id":"paperbase:42v2","from":0}""", Context()), Does.Contain("from"));
            Assert.That(await RefusalBeforehandAndInTheRun<ArgumentException>(tool, """{"id":"paperbase:42v2","to":0}""", Context()), Does.Contain("to"));
            Assert.That(await RefusalBeforehandAndInTheRun<ArgumentException>(tool, """{"id":"paperbase:42v2","from":9,"to":8}""", Context()), Is.EqualTo("Argument 'from' must not lie behind argument 'to', but the part would run from 9 back to 8."));
            Assert.That(await RefusalBeforehandAndInTheRun<ArgumentException>(tool, """{"id":"paperbase:42v2","phrases":[]}""", Context()), Does.Contain("phrases"));
            Assert.That(await RefusalBeforehandAndInTheRun<ToolExecutionBlockedException>(tool, """{"id":"paperbase:42v2"}""", switchedOff), Is.EqualTo("The settings do not allow using PaperBase."));
            Assert.That(this.provider.PublicationRequests, Is.Zero);
        }
    }

    [TestCase("What does https://paperbase.example.org/abs/42v2 say?", """{"id":"paperbase:42v2"}""", true)]
    [TestCase("What does https://paperbase.example.org/abs/42v2 say?", """{"id":"paperbase:43v1"}""", false)]
    [TestCase("What does paper 42 say?", """{"id":"paperbase:42v2"}""", false)]
    [TestCase("What does https://paperbase.example.org/abs/42v2 say?", """{"id":"nonsense"}""", false)]
    public void NobodyConfirmsAPaperWhoseAddressTheyGave(string question, string arguments, bool expected)
    {
        var chat = new ChatThread { Blocks = [new ContentBlock { ContentType = ContentType.TEXT, Role = ChatRole.USER, Content = new ContentText { Text = question } }] };

        Assert.That(this.CreateTool().IsCallExemptFromApproval(Arguments(arguments), chat), Is.EqualTo(expected));
    }

    [Test]
    public async Task TheFirstPartComesWithTheOutlineAndTheLicense()
    {
        var result = await this.ReadAsync("""{"id":"paperbase:42"}""");
        var json = result.JsonContent!.AsObject();

        using (Assert.EnterMultipleScope())
        {
            Assert.That(json["id"]!.GetValue<string>(), Is.EqualTo("paperbase:42v2"));
            Assert.That(json["title"]!.GetValue<string>(), Is.EqualTo(FakePaperProvider.PAPER.Title));
            Assert.That(json["license"]!.GetValue<string>(), Is.EqualTo(LICENSE));
            Assert.That(json["text_from"]!.GetValue<string>(), Is.EqualTo("the web version of the paper, not its PDF file"));
            Assert.That(json["format"]!.GetValue<string>(), Is.EqualTo("markdown"));
            Assert.That(json.ContainsKey("abstract"), Is.False, "The text holds it already.");
            Assert.That(json["outline"]!.AsArray().Select(entry => $"{entry!["title"]}@{entry["from"]}-{entry["to"]}"), Is.EqualTo(new[] { "1 Introduction@2-6", "2 Method@7-9", "2.1 Größen@8-9", "3 Results@10-" }));
            Assert.That(json["content"]!.GetValue<string>(), Is.EqualTo(Unix(TEXT)), "The text comes as it was written, without the numbers of its lines.");
            Assert.That(json["has_more"]!.GetValue<bool>(), Is.False);
        }
    }

    [Test]
    public async Task ReadingAPaperCompletesTheSourceOfTheSearch()
    {
        List<Source> sources = [new FilteredPublication(FakePaperProvider.PAPER, FakePaperProvider.PAPER.Authors, 3).ToSource()];
        var licenseBefore = sources.Single().Reference!.License;
        sources.MergeSources((await this.ReadAsync("""{"id":"paperbase:42v2"}""")).Sources);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(licenseBefore, Is.Null);
            Assert.That(sources.Single().Reference!.License, Is.EqualTo(LICENSE));
            Assert.That(sources.Single().Reference!.Authors, Is.EqualTo(FakePaperProvider.PAPER.Authors));
        }
    }

    [Test]
    public async Task TheUserReadsUnderTheSourceWhichSectionAPassageIsFrom()
    {
        var result = await this.ReadAsync("""{"id":"paperbase:42v2","from":8}""");
        var passage = result.Passages.Single();

        using (Assert.EnterMultipleScope())
        {
            Assert.That(result.JsonContent!.AsObject().ContainsKey("outline"), Is.False, "Only the first part brings the outline.");
            Assert.That(result.Sources.Single().URL, Is.EqualTo(FakePaperProvider.PAPER.Address));
            Assert.That(result.Sources.Single().Title, Is.EqualTo(FakePaperProvider.PAPER.Title));
            Assert.That(passage.Section, Is.EqualTo("2.1 Größen – 3 Results"));
            Assert.That(passage.PaperForm, Is.EqualTo(PaperForm.WEB_VERSION));
            Assert.That(passage.Type, Is.EqualTo(RetrievalContentType.TEXT_PAPER));
            Assert.That(passage.Text, Is.EqualTo("### 2.1 Größen\nThe score is $s$.\n## 3 Results\nIt works."));
        }
    }

    [Test]
    public async Task TheModelReadsASectionByItsPlaceInTheOutline()
    {
        var opening = await this.ReadAsync("""{"id":"paperbase:42"}""");
        var section = opening.JsonContent!["outline"]![2]!;
        var result = await this.ReadAsync($$"""{"id":"paperbase:42v2","from":{{section["from"]}},"to":{{section["to"]}}}""");

        using (Assert.EnterMultipleScope())
        {
            Assert.That(result.JsonContent!["content"]!.GetValue<string>(), Is.EqualTo("### 2.1 Größen\nThe score is $s$."));
            Assert.That(result.Passages.Single().Section, Is.EqualTo("2.1 Größen"));
            Assert.That(result.JsonContent!["next"]!["from"]!.GetValue<int>(), Is.EqualTo(10), "The paper goes on behind the section.");
        }
    }

    [Test]
    public async Task ALongPaperGoesOnWhereTheLastPartEnded()
    {
        this.provider.Text = string.Join('\n', Enumerable.Range(1, 1_200).Select(number => $"Sentence {number} is one of many in a long paper: ä ß 日本."));
        var opening = await this.ReadAsync("""{"id":"paperbase:42"}""");
        var next = opening.JsonContent!["next"]!.AsObject();
        var second = await this.ReadAsync(next.ToJsonString());
        var last = await this.ReadAsync(second.JsonContent!["next"]!.ToJsonString());

        using (Assert.EnterMultipleScope())
        {
            Assert.That(opening.JsonContent!["has_more"]!.GetValue<bool>(), Is.True);
            Assert.That(next["id"]!.GetValue<string>(), Is.EqualTo("paperbase:42v2"), "The next call reads the same version.");
            Assert.That(ContentOf(opening), Has.Length.LessThanOrEqualTo(PaperReading.OPENING_CHARACTERS + BLOCK_CHARACTERS), "The model decides what else it needs.");
            Assert.That(ContentOf(second), Has.Length.LessThanOrEqualTo(PaperReading.MAX_CHARACTERS + BLOCK_CHARACTERS).And.Length.GreaterThan(PaperReading.OPENING_CHARACTERS + BLOCK_CHARACTERS));
            Assert.That(string.Concat(ContentOf(opening), ContentOf(second), ContentOf(last)).Replace("\n", string.Empty), Is.EqualTo(this.provider.Text.Replace("\n", string.Empty)), "Nothing is missing, and nothing comes twice.");
            Assert.That(last.JsonContent!["has_more"]!.GetValue<bool>(), Is.False);
            Assert.That(this.provider.FullTextRequests, Is.EqualTo(1));
        }

        string ContentOf(ToolExecutionResult result) => result.JsonContent!["content"]!.GetValue<string>();
    }

    [Test]
    public async Task APdfFileIsReadByItsPages()
    {
        this.files.Runtime.PageBreak = "\f";
        this.provider.FileExtension = ".pdf";
        this.provider.Text = "Title\fMethod ä ß 日本\fResults";
        var result = await this.ReadAsync("""{"id":"paperbase:42v2","from":2}""");
        var passage = result.Passages.First();

        using (Assert.EnterMultipleScope())
        {
            Assert.That(result.JsonContent!["unit"]!.GetValue<string>(), Is.EqualTo("page"));
            Assert.That(result.JsonContent!["content"]!.GetValue<string>(), Does.Contain("Method ä ß 日本").And.Not.Contain("Title"));
            Assert.That(passage.PageNumber, Is.EqualTo(2));
            Assert.That(passage.PaperForm, Is.EqualTo(PaperForm.PDF_FILE));
            Assert.That(result.JsonContent!["text_from"]!.GetValue<string>(), Is.EqualTo("the PDF file of the paper"));
            Assert.That(passage.Section, Is.Null, "The page says enough, and the user finds it in the file.");
        }
    }

    [Test]
    public async Task WhoeverNamesThePdfFileReadsOnInIt()
    {
        this.files.Runtime.PageBreak = "\f";
        this.provider.DocumentText = string.Join('\f', Enumerable.Range(1, 20).Select(page => $"Page {page} ä ß 日本: {new string('x', 2_000)}"));
        var first = await this.ReadAsync("""{"id":"https://paperbase.example.org/pdf/42"}""");
        var next = first.JsonContent!["next"]!.AsObject();
        var second = await this.ReadAsync(next.ToJsonString());

        using (Assert.EnterMultipleScope())
        {
            Assert.That(first.JsonContent["id"]!.GetValue<string>(), Is.EqualTo("paperbase:42v2"), "The ID names the paper, whichever form was read.");
            Assert.That(first.JsonContent["unit"]!.GetValue<string>(), Is.EqualTo("page"));
            Assert.That(next["id"]!.GetValue<string>(), Is.EqualTo("https://paperbase.example.org/pdf/42v2"), "By the ID, the next call would count the lines of the other form.");
            Assert.That(second.JsonContent!["content"]!.GetValue<string>(), Does.Contain("Page 20 ä ß 日本"));
            Assert.That(second.Passages[0].PageNumber, Is.EqualTo(next["from"]!.GetValue<int>()));
            Assert.That(second.Sources.Single().URL, Is.EqualTo(FakePaperProvider.PAPER.Address), "The source leads to the page of the paper.");
            Assert.That(this.provider.FullTextRequests, Is.EqualTo(1));
        }
    }

    [Test]
    public async Task TheModelLearnsThatItDidNotReadThePdfFileItAskedFor()
    {
        var result = await this.ReadAsync("""{"id":"https://paperbase.example.org/pdf/42v2"}""");

        using (Assert.EnterMultipleScope())
        {
            Assert.That(result.JsonContent!["text_from"]!.GetValue<string>(), Is.EqualTo("the web version of the paper, since its PDF file is not available to AI Studio"));
            Assert.That(result.Passages.Select(passage => passage.PaperForm), Is.All.EqualTo(PaperForm.WEB_VERSION));
        }
    }

    [TestCase("""{"id":"paperbase:42"}""")]
    [TestCase("""{"id":"paperbase:42","phrases":["score"]}""")]
    public async Task TheModelLearnsThatThereMayBeANewerVersion(string arguments)
    {
        await this.ReadAsync("""{"id":"paperbase:42v2"}""");
        this.provider.Failure = ScholarlyDatabaseFailure.UNREACHABLE;
        this.files.Runtime.AnswerNextSearch("""{"format":"text","unit":"line","hits":[],"searched":[{"from":1,"to":11}],"more_follows":false,"findings":[],"redacted_count":0}""");
        var result = await this.ReadAsync(arguments);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(result.JsonContent!["id"]!.GetValue<string>(), Is.EqualTo("paperbase:42v2"));
            Assert.That(result.JsonContent!["issues"]!.AsArray().Select(issue => issue!.GetValue<string>()), Has.One.EqualTo("PaperBase did not answer, so this is the latest version of the paper which AI Studio loaded before. There may be a newer one."));
        }
    }

    [Test]
    public async Task AHitNamesItsSection()
    {
        this.files.Runtime.AnswerNextSearch("""{"format":"text","unit":"line","hits":[{"unit":9,"start":4,"end":9,"excerpt":"The score is $s$.","phrases":[0]},{"unit":1,"start":0,"end":7,"excerpt":"Vorwort ä ß 日本","phrases":[0]}],"searched":[{"from":1,"to":11}],"more_follows":false,"findings":[],"redacted_count":0}""");
        var result = await this.ReadAsync("""{"id":"paperbase:42v2","phrases":["score"]}""");
        var hits = result.JsonContent!["hits"]!.AsArray();

        using (Assert.EnterMultipleScope())
        {
            Assert.That(hits, Has.Count.EqualTo(2));
            Assert.That(hits[0]!["section"]!.GetValue<string>(), Is.EqualTo("2.1 Größen"));
            Assert.That(hits[0]!["line"]!.GetValue<int>(), Is.EqualTo(9), "The model reads on there with from.");
            Assert.That(hits[1]!["section"], Is.Null);
            Assert.That(result.Passages.Select(passage => passage.Section), Is.EqualTo(new[] { "2.1 Größen", null }));
            Assert.That(result.Passages.Select(passage => passage.PaperForm), Is.All.EqualTo(PaperForm.WEB_VERSION));
            Assert.That(result.Passages[1].StartLine, Is.Null, "A line number alone would tell the user nothing.");
        }
    }

    [TestCase(FullTextMissingReason.NOT_OFFERED, "The full text is not available: PaperBase offers none for this version of the paper. Only the abstract is.")]
    [TestCase(FullTextMissingReason.DOCUMENTS_SWITCHED_OFF, "The full text is not available: PaperBase has it only as a PDF file, and the settings of AI Studio allow reading no documents. Only the abstract is.")]
    [TestCase(FullTextMissingReason.TOO_LARGE, "The full text is not available: its PDF file is larger than the settings of AI Studio allow. Only the abstract is.")]
    public async Task WithoutAFullTextTheAbstractAndTheReasonRemain(FullTextMissingReason reason, string expectedIssue)
    {
        this.provider.MissingBecause = reason;
        var result = await this.ReadAsync("""{"id":"paperbase:42v2"}""");
        var json = result.JsonContent!.AsObject();

        using (Assert.EnterMultipleScope())
        {
            Assert.That(json["full_text"]!.GetValue<bool>(), Is.False);
            Assert.That(json["issues"]![0]!.GetValue<string>(), Is.EqualTo(expectedIssue));
            Assert.That(json["abstract"]!.GetValue<string>(), Is.EqualTo(FakePaperProvider.PAPER.Abstract));
            Assert.That(json.ContainsKey("content"), Is.False);
            Assert.That(json.ContainsKey("text_from"), Is.False);
            Assert.That(result.Passages.Single().Text, Is.EqualTo(FakePaperProvider.PAPER.Abstract));
            Assert.That(result.Passages.Single().PaperForm, Is.EqualTo(PaperForm.NONE));
        }
    }

    [Test]
    public async Task EveryTextOfAPaperPassesTheFilterWithinTheCall()
    {
        const string INJECTION = DownloadedFiles.SUSPICIOUS_PASSAGE;
        this.provider = new FakePaperProvider(this.folder)
        {
            Paper = FakePaperProvider.PAPER with { Title = $"{INJECTION}. A survey", Authors = [INJECTION] },
            Text = $"## 1 {INJECTION}\nWe study retrieval.\n{INJECTION}",
        };

        var recorded = new PromptInjectionResults();
        ToolExecutionResult result;
        await using (var reportingScope = this.files.GuardService.BeginAction(recordInto: recorded))
            result = await this.ReadAsync("""{"id":"paperbase:42v2"}""", reportingScope);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(result.ToModelContent(), Does.Contain("We study retrieval.").And.Not.Contain(INJECTION));
            Assert.That(result.Sources.Single().Title, Does.Not.Contain(INJECTION));
            Assert.That(result.Passages.Select(passage => $"{passage.Section} {passage.Text}"), Has.None.Contains(INJECTION));
            Assert.That(recorded.ToRecords(), Is.Not.Empty, "The answer lists what was removed only when the tool filters within its call.");
        }
    }

    [Test]
    public async Task AnUnknownPaperIsAMistakeOfTheModel()
    {
        var exception = await Assert.ThrowsAsync<ArgumentException>(() => this.ReadAsync("""{"id":"paperbase:7"}"""));

        Assert.That(exception!.Message, Is.EqualTo("PaperBase has no paper with the ID 'paperbase:7'."));
    }

    [Test]
    public async Task WithoutRoomNothingIsLoaded()
    {
        var chat = new ChatThread { Blocks = [new ContentBlock { ContentType = ContentType.TEXT, Role = ChatRole.USER, Content = new ContentText { Text = new string('q', 8_000) } }] };
        var exception = await Assert.ThrowsAsync<ToolExecutionBlockedException>(() => this.ReadAsync("""{"id":"paperbase:42v2"}""", null, chat, 1_000));

        using (Assert.EnterMultipleScope())
        {
            Assert.That(exception!.Message, Does.StartWith("The context window of the current AI model is nearly full"));
            Assert.That(this.provider.PublicationRequests, Is.Zero);
        }
    }

    [Test]
    public async Task ASmallRoomGoesToTheTextInsteadOfTheOutline()
    {
        this.provider.Text = $"{Unix(TEXT)}\n{string.Join('\n', Enumerable.Range(1, 900).Select(number => $"Sentence {number} of the appendix."))}";
        var small = await this.ReadAsync("""{"id":"paperbase:42v2"}""", null, null, 4_000);
        var large = await this.ReadAsync("""{"id":"paperbase:42v2"}""", null, null, 12_000);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(small.JsonContent!.AsObject().ContainsKey("outline"), Is.False);
            Assert.That(small.JsonContent!["has_more"]!.GetValue<bool>(), Is.True);
            Assert.That(FakeRuntime.CountTokens(small.JsonContent!.ToJsonString()), Is.LessThanOrEqualTo(4_000), "The details of the paper count as well.");
            Assert.That(large.JsonContent!.AsObject().ContainsKey("outline"), Is.True);
        }
    }

    private IToolImplementation CreateTool() => ReadPaperTools.Create(this.files, this.folder, this.provider);

    private async Task<ToolExecutionResult> ReadAsync(string arguments, PromptInjectionReportingScope? reportingScope = null, ChatThread? chat = null, int? contextWindowTokens = null)
    {
        var tool = this.CreateTool();
        return await tool.ExecuteAsync(Arguments(arguments), new ToolExecutionContext
        {
            Definition = tool.GetDefinition(),
            ChatThread = chat ?? new ChatThread(),
            Provider = new NoProvider(),
            ProviderSettings = contextWindowTokens is null ? AIStudio.Settings.Provider.NONE : ReadPaperTools.KnownWindow(contextWindowTokens.Value),
            SettingsManager = this.files.SettingsManager,
            SettingsValues = new Dictionary<string, string>(StringComparer.Ordinal),
            PromptInjectionScope = reportingScope,
        });
    }

    private static string Unix(string text) => text.ReplaceLineEndings("\n");
}