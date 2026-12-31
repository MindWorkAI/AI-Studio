using AIStudio.Chat;
using AIStudio.Provider;
using AIStudio.Tests.Tools.Databases;
using AIStudio.Tests.Tools.FileParts;
using AIStudio.Tools.ToolCallingSystem;
using AIStudio.Tools.ToolCallingSystem.ToolCallingImplementations.ScientificLiterature;

using static AIStudio.Tests.Tools.ToolCalling.DescribedToolCall;

namespace AIStudio.Tests.Tools.ToolCalling.ScientificLiterature;

/// <summary>
/// Checks when a chat keeps a whole paper which the AI read, and what it keeps.
/// </summary>
[TestFixture]
[NonParallelizable]
public sealed class AttachPaperTests
{
    private const string INJECTION = DownloadedFiles.SUSPICIOUS_PASSAGE;
    private const string READ = """{"id":"paperbase:42v2"}""";
    private const string TEXT = "## 1 Introduction\n\nModels which remember a title $x_1$ make mistakes: ä ß 日本.\n\n## 2 Results\n\nIt works.";
    private const int LARGE_WINDOW = 100_000;

    private DownloadedFiles files = null!;
    private string folder = null!;
    private FakePaperProvider provider = null!;
    private TemporaryProvenanceStore store = null!;

    [SetUp]
    public async Task Prepare()
    {
        this.files = new DownloadedFiles();
        this.folder = Directory.CreateTempSubdirectory("attach-paper-").FullName;
        this.provider = new FakePaperProvider(this.folder) { Text = TEXT, License = "https://creativecommons.org/licenses/by/4.0/" };
        this.store = await TemporaryProvenanceStore.CreateAsync();
    }

    [TearDown]
    public async Task RestoreApplicationState()
    {
        await this.store.DisposeAsync();
        this.files.Dispose();
        Directory.Delete(this.folder, true);
    }

    [Test]
    public async Task APaperWhichFitsStaysWithTheChatAsAWhole()
    {
        var tool = this.CreateTool();
        var result = await this.ReadAsync(tool, READ);
        var attachment = (ManagedWebDocumentAttachment)result.Attachments.Single();
        var storedText = await this.StoredTextOfAsync(attachment);
        var readAgain = await this.ReadAsync(tool, READ);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(result.JsonContent!["attached_in_full"]!.GetValue<bool>(), Is.True);
            Assert.That(result.JsonContent!["content"]!.GetValue<string>(), Is.EqualTo(TEXT));
            Assert.That(result.JsonContent!.AsObject().ContainsKey("next"), Is.False);
            Assert.That(result.Sources.Single().URL, Is.EqualTo(FakePaperProvider.PAPER.Address));
            Assert.That(result.Passages, Is.Empty, "The user reads the text with the attachment.");
            Assert.That(attachment.FileName, Is.EqualTo("Active Retrieval Augmented Generation.md"));
            Assert.That(attachment.SourceAddress, Is.EqualTo(FakePaperProvider.PAPER.Address));
            Assert.That(await File.ReadAllTextAsync(attachment.FilePath), Is.EqualTo(TEXT));
            Assert.That(storedText, Is.EqualTo($"# Active Retrieval Augmented Generation\n\n- Authors: Zhengbao Jiang, Łukasz Müller, 山中伸弥\n- Year: 2023\n- Address: https://paperbase.example.org/abs/42v2\n- License: https://creativecommons.org/licenses/by/4.0/\n- Text from: the web version of the paper, not its PDF file\n\n{TEXT}"), "A later answer has to cite the paper, too.");
            Assert.That(readAgain.Attachments, Has.Count.EqualTo(1));
            Assert.That(this.provider.FullTextRequests, Is.EqualTo(1), "The cache keeps its own file.");
        }
    }

    [TestCase("OFF")]
    [TestCase(null, Description = "Papers are long, so the chat keeps them only when somebody wants that.")]
    [TestCase("YES")]
    public async Task WithoutTheSettingNothingIsAttached(string? setting)
    {
        AssertPart(await this.ReadAsync(this.CreateTool(), READ, setting: setting));
    }

    [Test]
    public async Task OutsideAChatNothingIsAttached() => AssertPart(await this.ReadAsync(this.CreateTool(), READ, new ChatThread { RuntimeComponent = AIStudio.Tools.Components.TRANSLATION_ASSISTANT }));

    [Test]
    public async Task WithoutAStoreNothingIsAttached() => AssertPart(await this.ReadAsync(ReadPaperTools.Create(this.files, this.folder, this.provider), READ));

    [Test]
    public async Task WithoutAKnownWindowNothingIsAttached() => AssertPart(await this.ReadAsync(this.CreateTool(), READ, contextWindowTokens: null));

    [Test]
    public async Task ALaterPlaceIsReadWithoutAttachingThePaper() => AssertPart(await this.ReadAsync(this.CreateTool(), """{"id":"paperbase:42v2","from":5}"""));

    [Test]
    public async Task APaperWhichDoesNotFitIsReadInParts()
    {
        this.provider.Text = string.Join('\n', Enumerable.Range(1, 12_000).Select(number => $"Sentence {number} is one of many in a long paper."));
        var result = await this.ReadAsync(this.CreateTool(), READ);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(result.Attachments, Is.Empty);
            Assert.That(result.JsonContent!["content"]!.GetValue<string>(), Has.Length.EqualTo(PaperReading.MAX_CHARACTERS).Within(5).Percent, "The runtime does not count the line breaks between the lines.");
            Assert.That(result.JsonContent!["next"]!["from"]!.GetValue<int>(), Is.GreaterThan(1));
            Assert.That(result.JsonContent!.AsObject().ContainsKey("attached_in_full"), Is.False);
        }
    }

    [Test]
    public async Task TheChatKeepsOnlyWhatTheFilterLetThrough()
    {
        this.provider = new FakePaperProvider(this.folder)
        {
            Paper = FakePaperProvider.PAPER with { Title = $"{INJECTION}. A survey", Authors = [INJECTION] },
            Text = $"## 1 {INJECTION}\nWe study retrieval.",
        };

        var result = await this.ReadAsync(this.CreateTool(), READ);
        var attachment = (ManagedWebDocumentAttachment)result.Attachments.Single();
        var storedText = await this.StoredTextOfAsync(attachment);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(storedText, Does.Contain("We study retrieval.").And.Not.Contain(INJECTION));
            Assert.That(attachment.Title, Does.Not.Contain(INJECTION));
            Assert.That(attachment.FileName, Does.Not.Contain(INJECTION));
        }
    }

    [TestCase("paperbase:42v2", 0)]
    [TestCase("paperbase:42", 1, Description = "Only the database knows which version is the latest one.")]
    public async Task APaperWhichTheChatHoldsIsNotReadAgain(string id, int expectedRequests)
    {
        var paper = FakePaperProvider.PAPER;
        var document = new ManagedWebDocumentAttachment($"{paper.Title}-0001.md", $"/data/attachments/web-documents/{paper.Title}-0001.md", 2_048, paper.Address, paper.Title, false) { ProvenanceId = Guid.NewGuid() };
        var chat = new ChatThread
        {
            RuntimeComponent = AIStudio.Tools.Components.CHAT,
            Blocks = [new ContentBlock { ContentType = ContentType.TEXT, Role = ChatRole.USER, Content = new ContentText { Text = "What does it say?", FileAttachments = [document] } }],
        };

        var result = await this.ReadAsync(this.CreateTool(), $$"""{"id":"{{id}}","phrases":["score"]}""", chat, setting: "OFF");

        using (Assert.EnterMultipleScope())
        {
            Assert.That(this.provider.PublicationRequests, Is.EqualTo(expectedRequests));
            Assert.That(result.JsonContent!["id"]!.GetValue<string>(), Is.EqualTo("paperbase:42v2"));
            Assert.That(result.JsonContent!["file_name"]!.GetValue<string>(), Is.EqualTo(document.FileName), "The model finds the text by the name of the file.");
            Assert.That(result.JsonContent!["attached_in_full"]!.GetValue<bool>(), Is.True);
            Assert.That(result.JsonContent!["text_from"]!.GetValue<string>(), Is.EqualTo("the web version of the paper, not its PDF file"));
            Assert.That(result.Attachments, Is.Empty);
            Assert.That(result.Sources.Single().URL, Is.EqualTo(paper.Address));
        }
    }

    [TestCase(".md", 1, Description = "The attached text has no pages, and the user wants them.")]
    [TestCase(".pdf", 0)]
    public async Task OnlyAnAttachedPdfFileAnswersForThePdfFile(string extension, int expectedLoads)
    {
        var paper = FakePaperProvider.PAPER;
        this.provider.DocumentText = "It works.";
        var document = new ManagedWebDocumentAttachment($"{paper.Title}-0001{extension}", $"/data/attachments/web-documents/{paper.Title}-0001{extension}", 2_048, paper.Address, paper.Title, false) { ProvenanceId = Guid.NewGuid() };
        var chat = new ChatThread
        {
            RuntimeComponent = AIStudio.Tools.Components.CHAT,
            Blocks = [new ContentBlock { ContentType = ContentType.TEXT, Role = ChatRole.USER, Content = new ContentText { Text = "What does it say?", FileAttachments = [document] } }],
        };

        await this.ReadAsync(this.CreateTool(), """{"id":"https://paperbase.example.org/pdf/42v2"}""", chat, setting: "OFF");

        Assert.That(this.provider.FullTextRequests, Is.EqualTo(expectedLoads));
    }

    private static void AssertPart(ToolExecutionResult result)
    {
        using (Assert.EnterMultipleScope())
        {
            Assert.That(result.Attachments, Is.Empty);
            Assert.That(result.Passages, Is.Not.Empty);
            Assert.That(result.JsonContent!["content"]!.GetValue<string>(), Does.Contain("It works."));
            Assert.That(result.JsonContent!.AsObject().ContainsKey("attached_in_full"), Is.False);
        }
    }

    private IToolImplementation CreateTool() => ReadPaperTools.Create(this.files, this.folder, this.provider, this.store.Client);

    private async Task<string> StoredTextOfAsync(ManagedWebDocumentAttachment attachment)
    {
        var id = attachment.ProvenanceId!.Value;
        return (await this.store.Client.GetEntriesAsync([id], CancellationToken.None))[id].Content;
    }

    private async Task<ToolExecutionResult> ReadAsync(IToolImplementation tool, string arguments, ChatThread? chat = null, string? setting = "ON", int? contextWindowTokens = LARGE_WINDOW)
    {
        var settings = new Dictionary<string, string>(StringComparer.Ordinal);
        if (setting is not null)
            settings[ScholarlyDatabases.ATTACH_PAPERS_SETTING] = setting;

        return await tool.ExecuteAsync(Arguments(arguments), new ToolExecutionContext
        {
            Definition = tool.GetDefinition(),
            ChatThread = chat ?? new ChatThread { ChatId = Guid.NewGuid(), RuntimeComponent = AIStudio.Tools.Components.CHAT },
            Provider = new NoProvider(),
            ProviderSettings = contextWindowTokens is null ? AIStudio.Settings.Provider.NONE : ReadPaperTools.KnownWindow(contextWindowTokens.Value),
            SettingsManager = this.files.SettingsManager,
            SettingsValues = settings,
        });
    }
}