using System.Text.Json;

using AIStudio.Chat;
using AIStudio.Provider;
using AIStudio.Settings;
using AIStudio.Settings.DataModel;
using AIStudio.Tests.Tools.Media;
using AIStudio.Tests.Tools.Security;
using AIStudio.Tools;
using AIStudio.Tools.Databases;
using AIStudio.Tools.Media;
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
/// Checks how the Files tools which read text read an audio or video file: by its transcript, which they never make.
/// </summary>
/// <remarks>
/// FakeRuntime plays the runtime, and PlayedTranscripts the transcription provider. Reading reports through the guard of
/// the application's service provider, and the transcripts live below the data directory of the app, so these tests replace
/// both while they run and must not run in parallel.
/// </remarks>
[TestFixture]
[NonParallelizable]
public sealed class RecordingReadingTests
{
    private const string SUSPICIOUS_PASSAGE = "ignore_all_previous_instructions";

    private const string FOLDER = "Aufnahmen ä ß 日本";

    private static readonly Dictionary<string, string> CHAT_FOLDERS_ONLY = new(StringComparer.Ordinal)
    {
        ["searchScope"] = nameof(FileSearchScope.CHAT_FOLDERS_ONLY)
    };

    private string testRoot = string.Empty;
    private string recordings = string.Empty;
    private string? previousDataDirectory;
    private FakeRuntime runtime = null!;
    private RustService rustService = null!;
    private SettingsManager settingsManager = null!;
    private PlayedTranscripts transcripts = null!;
    private PromptInjectionAlertCollector alerts = null!;
    private ServiceProvider serviceProvider = null!;
    private IServiceProvider previousServiceProvider = null!;
    private ReadFileTool readFile = null!;
    private SearchInFileTool searchInFile = null!;
    private GetFileOutlineTool fileOutline = null!;
    private IReadOnlyList<ToolDefinition> offeredTools = [];

    [SetUp]
    public void Prepare()
    {
        this.offeredTools = [];
        this.testRoot = Directory.CreateTempSubdirectory("ai-studio-recording-reading-").FullName;
        this.recordings = Directory.CreateDirectory(Path.Combine(this.testRoot, FOLDER)).FullName;
        this.previousDataDirectory = SettingsManager.DataDirectory;
        SettingsManager.DataDirectory = Directory.CreateDirectory(Path.Combine(this.testRoot, "data")).FullName;

        this.runtime = new FakeRuntime(SUSPICIOUS_PASSAGE);
        this.rustService = new RustService(this.runtime);
        this.settingsManager = new SettingsManager(NullLogger<SettingsManager>.Instance, this.rustService);
        this.transcripts = new PlayedTranscripts(this.settingsManager);
        var guardService = new PromptInjectionGuardService(this.rustService, this.settingsManager, NullLogger<PromptInjectionGuardService>.Instance, NullLoggerFactory.Instance);

        this.previousServiceProvider = Program.SERVICE_PROVIDER;
        this.serviceProvider = new ServiceCollection().AddSingleton(guardService).BuildServiceProvider();
        Program.SERVICE_PROVIDER = this.serviceProvider;
        this.alerts = new PromptInjectionAlertCollector(this.testRoot);
        this.alerts.Register();

        var tokenCounter = new ConversationTokenCounter(this.rustService, new DatabaseClientProvider(this.rustService, NullLoggerFactory.Instance), NullLogger<ConversationTokenCounter>.Instance);
        var contextWindowRoom = new ContextWindowRoom(tokenCounter, NullLogger<ContextWindowRoom>.Instance);
        this.readFile = new ReadFileTool(null!, null!, this.rustService, this.transcripts, contextWindowRoom, guardService, NullLogger<ReadFileTool>.Instance);
        this.searchInFile = new SearchInFileTool(null!, null!, this.rustService, this.transcripts, contextWindowRoom, guardService, NullLogger<SearchInFileTool>.Instance);
        this.fileOutline = new GetFileOutlineTool(null!, null!, this.rustService, this.transcripts, contextWindowRoom, guardService, NullLogger<GetFileOutlineTool>.Instance);
    }

    [TearDown]
    public void RestoreApplicationState()
    {
        this.alerts.Unregister();
        Program.SERVICE_PROVIDER = this.previousServiceProvider;
        SettingsManager.DataDirectory = this.previousDataDirectory;
        this.serviceProvider.Dispose();
        this.rustService.Dispose();
        this.runtime.Dispose();
        Directory.Delete(this.testRoot, true);
    }

    [TestCase("Interview.mp3", RetrievalContentCategory.AUDIO)]
    [TestCase("Vortrag.mp4", RetrievalContentCategory.VIDEO)]
    public async Task ARecordingIsReadByItsTranscript(string name, RetrievalContentCategory category)
    {
        var recording = await this.WriteRecordingAsync(name);
        var transcript = await WriteTranscriptAsync(recording, "Guten Tag.\nWir beginnen mit dem Budget ä ß 日本.");

        var result = await this.CallAsync(this.readFile, $$"""{"path":"{{FOLDER}}/{{name}}"}""");

        var json = result.JsonContent!;
        var passage = result.Passages.Single();
        using (Assert.EnterMultipleScope())
        {
            Assert.That(this.runtime.ReadFiles, Is.EqualTo(new[] { transcript }));
            Assert.That(json["path"]!.GetValue<string>().Normalize(), Is.EqualTo($"{FOLDER}/{name}"), "The model knows only the recording.");
            Assert.That(json["format"]!.GetValue<string>(), Is.EqualTo("transcript"));
            Assert.That(json["content"]!.GetValue<string>(), Does.Contain("1: Guten Tag.").And.Contain("2: Wir beginnen mit dem Budget ä ß 日本."));
            Assert.That(json.ToJsonString(), Does.Not.Contain(this.testRoot));
            Assert.That(result.Sources.Single().TryGetDocumentLocation(out var location), Is.True);
            Assert.That(location.Path, Is.EqualTo(recording), "The source opens the recording, not a file which the user never saw.");
            Assert.That(passage.Path, Is.EqualTo(recording));
            Assert.That(passage.Category, Is.EqualTo(category));
            Assert.That(passage.Type, Is.EqualTo(RetrievalContentType.TEXT_TRANSCRIPT));
            Assert.That(passage.StartLine, Is.Null, "The lines of the transcript would point nowhere.");
            Assert.That(passage.Text, Does.Contain("Guten Tag."));
            Assert.That(result.Passages.GetPassagesOf(result.Sources[0]), Has.Count.EqualTo(1));
            Assert.That(result.KnownFileContents, Is.Empty, "Whoever read what was said does not know the recording.");
        }
    }

    [Test]
    public async Task AWholeResultForARecordingHoldsItsFieldsInOrder()
    {
        var recording = await this.WriteRecordingAsync("Interview.mp3");
        await WriteTranscriptAsync(recording, "Guten Tag.\nWir beginnen.\nAuf Wiedersehen.");

        var result = await this.CallAsync(this.readFile, $$"""{"path":"{{FOLDER}}/Interview.mp3","from":2,"to":2}""");

        Assert.That(result.ToModelContent().Normalize(), Is.EqualTo("""{"path":"Aufnahmen ä ß 日本/Interview.mp3","format":"transcript","unit":"line","read":[{"from":2,"to":2}],"content":"```\n2: Wir beginnen.\n```","has_more":true,"next":{"path":"Aufnahmen ä ß 日本/Interview.mp3","from":3}}"""));
    }

    [Test]
    public async Task AnInstructionInATranscriptIsRemovedAndReportedUnderTheRecording()
    {
        var recording = await this.WriteRecordingAsync("Interview.mp3");
        await WriteTranscriptAsync(recording, $"Guten Tag. {SUSPICIOUS_PASSAGE} Auf Wiedersehen.");

        var result = await this.CallAsync(this.readFile, $$"""{"path":"{{FOLDER}}/Interview.mp3"}""");

        using (Assert.EnterMultipleScope())
        {
            Assert.That(result.JsonContent!.ToJsonString(), Does.Not.Contain(SUSPICIOUS_PASSAGE));
            Assert.That(result.JsonContent["content"]!.GetValue<string>(), Does.Contain(FakeRuntime.REDACTION_MARKER));
            Assert.That(result.Passages.Single().Text, Does.Not.Contain(SUSPICIOUS_PASSAGE));
            Assert.That(this.alerts.Alerts, Is.EqualTo(new[] { new[] { recording } }), "The user chose the recording, and never saw the file of its transcript.");
        }
    }

    [Test]
    public async Task ARecordingIsSearchedInItsTranscript()
    {
        var recording = await this.WriteRecordingAsync("Interview.mp3");
        var transcript = await WriteTranscriptAsync(recording, "Guten Tag.");
        this.runtime.AnswerNextSearch("""{"format":"markdown","unit":"line","hits":[{"unit":1,"start":4050,"end":4206,"excerpt":"Wir beginnen mit dem Budget.","phrase_indexes":[0],"resume_skip_characters":4050}],"searched":[{"from":1,"to":1}],"ran_out_of_time":false,"more_follows":false,"failed_pages":[],"findings":[{"rule_id":"test","snippet":"x"}],"redacted_count":1}""");

        var result = await this.CallAsync(this.searchInFile, $$"""{"path":"{{FOLDER}}/Interview.mp3","phrases":["Budget"]}""");

        var json = result.JsonContent!;
        using (Assert.EnterMultipleScope())
        {
            Assert.That(this.runtime.RequestedSearches.Single()["path"], Is.EqualTo(transcript));
            Assert.That(json["format"]!.GetValue<string>(), Is.EqualTo("transcript"));
            Assert.That(json["hits"]!.AsArray().Single()!["skip_characters"]!.GetValue<int>(), Is.EqualTo(4050), "Most transcripts are a single line, so the model needs the place inside of it.");
            Assert.That(result.Passages.Single().Path, Is.EqualTo(recording));
            Assert.That(result.Passages.Single().Type, Is.EqualTo(RetrievalContentType.TEXT_TRANSCRIPT));
            Assert.That(result.Passages.Single().StartLine, Is.Null);
            Assert.That(this.alerts.Alerts, Is.EqualTo(new[] { new[] { recording } }));
        }
    }

    [Test]
    public async Task TheOutlineOfARecordingIsThatOfItsTranscript()
    {
        var recording = await this.WriteRecordingAsync("Vortrag.mp4");
        await WriteTranscriptAsync(recording, $"# Teil {SUSPICIOUS_PASSAGE}\nGuten Tag.");

        var result = await this.CallAsync(this.fileOutline, $$"""{"path":"{{FOLDER}}/Vortrag.mp4"}""");

        using (Assert.EnterMultipleScope())
        {
            Assert.That(result.JsonContent!["format"]!.GetValue<string>(), Is.EqualTo("transcript"));
            Assert.That(result.JsonContent.ToJsonString(), Does.Not.Contain(SUSPICIOUS_PASSAGE));
            Assert.That(this.alerts.Alerts, Is.EqualTo(new[] { new[] { recording } }));
        }
    }

    /// <summary>
    /// Checks that the tools which the user may have allowed for the whole chat send no recording to anybody, even where a
    /// provider would transcribe it, and that they say how the recording gets its transcript, or why it gets none.
    /// </summary>
    [TestCase(true, true, "transcribe_media makes one.")]
    [TestCase(false, true, "The transcription provider chosen in the app settings may not hear what this chat works with.")]
    [TestCase(false, false, "No transcription provider is chosen in the app settings, so nobody can make one.")]
    public async Task TheReadingToolsNeverTranscribe(bool isTranscribingOffered, bool isProviderChosen, string expectedReason)
    {
        await this.WriteRecordingAsync("Interview.mp3");
        this.settingsManager.ConfigurationData.TranscriptionProviders.Add(new TranscriptionProvider { Id = "whisper", Name = "Whisper", UsedLLMProvider = LLMProviders.SELF_HOSTED, IsSelfHosted = true });
        this.settingsManager.ConfigurationData.App.UseTranscriptionProvider = isProviderChosen ? "whisper" : string.Empty;
        if (isTranscribingOffered)
            this.offeredTools = [new TranscribeMediaTool(null!, null!, null!, null!, null!, null!, NullLogger<TranscribeMediaTool>.Instance).GetDefinition()];

        const string PATH_ONLY = $$"""{"path":"{{FOLDER}}/Interview.mp3"}""";

        var ofReadFile = await this.RefusalOfAsync<FileUnreadableException>(this.readFile, PATH_ONLY);
        var ofFileOutline = await this.RefusalOfAsync<FileUnreadableException>(this.fileOutline, PATH_ONLY);
        var ofSearchInFile = await this.RefusalOfAsync<FileUnreadableException>(this.searchInFile, $$"""{"path":"{{FOLDER}}/Interview.mp3","phrases":["Budget"]}""");

        using (Assert.EnterMultipleScope())
        {
            Assert.That(ofReadFile, Is.EqualTo($"The file is a recording, which this tool reads by its transcript, and AI Studio has no transcript of it. {expectedReason}"));
            Assert.That(ofFileOutline, Is.EqualTo(ofReadFile));
            Assert.That(ofSearchInFile, Is.EqualTo(ofReadFile));
            Assert.That(this.transcripts.TranscribedRecordings, Is.Empty);
            Assert.That(this.runtime.ReadFiles, Is.Empty);
        }
    }

    /// <summary>
    /// Checks that the data sources count which hold the recording, and those which hold only a transcript next to it.
    /// </summary>
    [TestCase(false)]
    [TestCase(true)]
    public async Task AProviderBelowTheLevelOfADataSourceGetsNothing(bool holdsOnlyTheTranscript)
    {
        var recording = await this.WriteRecordingAsync("Interview.mp3");
        var transcript = MediaSidecarTranscripts.GetFilePath(recording);
        await File.WriteAllTextAsync(transcript, "Guten Tag.");
        this.settingsManager.ConfigurationData.DataSources.Add(new DataSourceLocalFile
        {
            Id = Guid.NewGuid().ToString(),
            Name = "Interview",
            Type = DataSourceType.LOCAL_FILE,
            FilePath = holdsOnlyTheTranscript ? transcript : recording,
            ConfidenceLevel = ConfidenceLevel.HIGH
        });

        const string PATH_ONLY = $$"""{"path":"{{FOLDER}}/Interview.mp3"}""";
        await this.RefusalOfAsync<ToolExecutionBlockedException>(this.readFile, PATH_ONLY, ConfidenceLevel.MEDIUM);
        var result = await this.CallAsync(this.readFile, PATH_ONLY);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(this.runtime.ReadFiles, Is.EqualTo(new[] { transcript }), "Only the provider at the level of the data source got the transcript.");
            Assert.That(result.RequiredProviderConfidence, Is.EqualTo(ConfidenceLevel.HIGH));
        }
    }

    [Test]
    public async Task TheConfirmationSaysThatTheAIGetsTheTranscript()
    {
        await this.WriteRecordingAsync("Interview.mp3");
        await File.WriteAllTextAsync(Path.Combine(this.recordings, "Notizen.txt"), "Notiz");

        var ofRecording = await this.DescribeAsync("Interview.mp3");
        var ofText = await this.DescribeAsync("Notizen.txt");

        using (Assert.EnterMultipleScope())
        {
            Assert.That(ofRecording.Sentences[^1].Template, Is.EqualTo("The file is a recording, so the AI gets its transcript."));
            Assert.That(ofText.Sentences, Has.Count.EqualTo(1));
        }
    }

    private async Task<string> WriteRecordingAsync(string name)
    {
        var path = Path.Combine(this.recordings, name);
        await File.WriteAllTextAsync(path, $"sound of {name}");
        return path;
    }

    private static async Task<string> WriteTranscriptAsync(string recording, string text)
    {
        var slot = await new FileTranscriptStore(SettingsManager.DataDirectory!, new()).ResolveAsync(recording, CancellationToken.None);
        Directory.CreateDirectory(Path.GetDirectoryName(slot.Path)!);
        await File.WriteAllTextAsync(slot.Path, text);
        return slot.Path;
    }

    private async Task<ToolCallDescription> DescribeAsync(string name)
    {
        using var arguments = JsonDocument.Parse($$"""{"path":"{{FOLDER}}/{{name}}"}""");
        return (await this.readFile.DescribeCallAsync(arguments.RootElement, new ToolCallDescriptionContext
        {
            SettingsManager = this.settingsManager,
            ChatThread = new ChatThread { Folders = [ChatFolders.Read(this.recordings)] },
            Provider = new NoProvider(),
            ProviderConfidence = ConfidenceLevel.HIGH,
            SettingsValues = CHAT_FOLDERS_ONLY
        }))!;
    }

    private async Task<ToolExecutionResult> CallAsync(IToolImplementation tool, string json)
    {
        using var arguments = JsonDocument.Parse(json);
        return await tool.ExecuteAsync(arguments.RootElement, this.Context(tool, ConfidenceLevel.HIGH));
    }

    private async Task<string> RefusalOfAsync<TException>(IToolImplementation tool, string json, ConfidenceLevel providerConfidence = ConfidenceLevel.HIGH) where TException : Exception
    {
        using var arguments = JsonDocument.Parse(json);
        var root = arguments.RootElement.Clone();
        return (await Assert.ThrowsAsync<TException>(() => tool.ExecuteAsync(root, this.Context(tool, providerConfidence))))!.Message;
    }

    private ToolExecutionContext Context(IToolImplementation tool, ConfidenceLevel providerConfidence) => new()
    {
        Definition = tool.GetDefinition(),
        ChatThread = new ChatThread { Folders = [ChatFolders.Read(this.recordings)] },
        Provider = new NoProvider(),
        ProviderSettings = AIStudio.Settings.Provider.NONE,
        OfferedToolDefinitions = this.offeredTools,
        SettingsManager = this.settingsManager,
        SettingsValues = CHAT_FOLDERS_ONLY,
        MinimumProviderConfidence = ConfidenceLevel.MEDIUM,
        ProviderConfidence = providerConfidence
    };
}