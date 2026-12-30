using System.Text.Json;
using System.Text.RegularExpressions;

using AIStudio.Chat;
using AIStudio.Provider;
using AIStudio.Settings;
using AIStudio.Settings.DataModel;
using AIStudio.Tests.Tools.ImageDescriptions;
using AIStudio.Tests.Tools.Media;
using AIStudio.Tests.Tools.Security;
using AIStudio.Tools;
using AIStudio.Tools.Databases;
using AIStudio.Tools.Media;
using AIStudio.Tools.RAG;
using AIStudio.Tools.Rust;
using AIStudio.Tools.Security;
using AIStudio.Tools.Services;
using AIStudio.Tools.ToolCallingSystem;
using AIStudio.Tools.ToolCallingSystem.ToolCallingImplementations.FileParts;
using AIStudio.Tools.ToolCallingSystem.ToolCallingImplementations.Files;

using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;

namespace AIStudio.Tests.Tools.FileSearch;

/// <summary>
/// Checks when Transcribe Audio and Video is offered, who hears a recording, what the model gets of it, and what the user
/// confirms.
/// </summary>
/// <remarks>
/// PlayedTranscripts plays the transcription provider, and FakeRuntime the runtime, which filters and counts four
/// characters as a token. The transcripts lie in the data folder of the app, and the restrictions of a chat ask the
/// application's service provider for the settings, so these tests replace both while they run and must not run in parallel.
/// </remarks>
[TestFixture]
[NonParallelizable]
public sealed partial class TranscribeMediaToolTests
{
    private const string SUSPICIOUS_PASSAGE = "ignore_all_previous_instructions";
    private const string FOLDER = "Aufnahmen ä ß 日本";
    private const string PATH_ONLY = $$"""{"path":"{{FOLDER}}/Interview.mp3"}""";
    private const string NOBODY_MAY_HEAR_IT = "No transcription provider is configured which may hear this recording, so AI Studio did not transcribe it.";

    private static readonly Dictionary<string, string> CHAT_FOLDERS_ONLY = new(StringComparer.Ordinal)
    {
        ["searchScope"] = nameof(FileSearchScope.CHAT_FOLDERS_ONLY)
    };

    private string testRoot = string.Empty;
    private string recordings = string.Empty;
    private string recordingPath = string.Empty;
    private string? previousDataDirectory;
    private FakeRuntime runtime = null!;
    private RustService rustService = null!;
    private SettingsManager settingsManager = null!;
    private PlayedTranscripts transcripts = null!;
    private PromptInjectionAlertCollector alerts = null!;
    private ServiceProvider serviceProvider = null!;
    private IServiceProvider previousServiceProvider = null!;
    private TranscribeMediaTool tool = null!;
    private ReadFileTool readFile = null!;

    [SetUp]
    public async Task Prepare()
    {
        this.testRoot = Directory.CreateTempSubdirectory("ai-studio-transcribe-media-").FullName;
        this.recordings = Directory.CreateDirectory(Path.Combine(this.testRoot, FOLDER)).FullName;
        this.recordingPath = await this.WriteFileAsync("Interview.mp3");
        this.previousDataDirectory = SettingsManager.DataDirectory;
        SettingsManager.DataDirectory = Directory.CreateDirectory(Path.Combine(this.testRoot, "data")).FullName;

        this.runtime = new FakeRuntime(SUSPICIOUS_PASSAGE);
        this.rustService = new RustService(this.runtime);
        this.settingsManager = new SettingsManager(NullLogger<SettingsManager>.Instance, this.rustService);
        this.UseProvider(LLMProviders.SELF_HOSTED);
        this.transcripts = new PlayedTranscripts(this.settingsManager);
        var guardService = new PromptInjectionGuardService(this.rustService, this.settingsManager, NullLogger<PromptInjectionGuardService>.Instance, NullLoggerFactory.Instance);

        this.previousServiceProvider = Program.SERVICE_PROVIDER;
        this.serviceProvider = new ServiceCollection().AddSingleton(this.settingsManager).AddSingleton(guardService).BuildServiceProvider();
        Program.SERVICE_PROVIDER = this.serviceProvider;
        this.alerts = new PromptInjectionAlertCollector(this.testRoot);
        this.alerts.Register();

        var tokenCounter = new ConversationTokenCounter(this.rustService, new DatabaseClientProvider(this.rustService, NullLoggerFactory.Instance), NullLogger<ConversationTokenCounter>.Instance);
        var contextWindowRoom = new ContextWindowRoom(tokenCounter, NullLogger<ContextWindowRoom>.Instance);
        var toolSettingsService = new ToolSettingsService(this.settingsManager, this.rustService, NullLogger<ToolSettingsService>.Instance);
        this.tool = new TranscribeMediaTool(toolSettingsService, null!, this.rustService, this.transcripts, contextWindowRoom, guardService, NullLogger<TranscribeMediaTool>.Instance);
        this.readFile = new ReadFileTool(toolSettingsService, null!, this.rustService, this.transcripts, contextWindowRoom, guardService, NullLogger<ReadFileTool>.Instance);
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

    [Test]
    public async Task ARecordingIsTranscribedOnceAndTheModelGetsTheTranscript()
    {
        var progress = new List<ToolProgress>();
        this.transcripts.Transcription = (reportProgress, _) =>
        {
            reportProgress(MediaTranscriptionPhase.TRANSCODING, 0.5);
            reportProgress(MediaTranscriptionPhase.UPLOADING, null);
            return Task.FromResult(MediaTranscriptionResult.Succeeded("Guten Tag ä ß 日本."));
        };

        var first = await this.TranscribeAsync(PATH_ONLY, this.Context(reportProgress: progress.Add));
        var second = await this.TranscribeAsync(PATH_ONLY);

        var json = first.JsonContent!;
        using (Assert.EnterMultipleScope())
        {
            Assert.That(this.transcripts.TranscribedRecordings, Is.EqualTo(new[] { this.recordingPath }), "The second call pays for nothing.");
            Assert.That(progress, Is.EqualTo(new[] { new ToolProgress("Preparing audio", 0.5), new ToolProgress("Transcribing") }));
            Assert.That(json["path"]!.GetValue<string>().Normalize(), Is.EqualTo($"{FOLDER}/Interview.mp3"));
            Assert.That(json["format"]!.GetValue<string>(), Is.EqualTo("transcript"));
            Assert.That(json["content"]!.GetValue<string>(), Does.Contain("Guten Tag ä ß 日本."));
            Assert.That(json["has_more"]!.GetValue<bool>(), Is.False);
            Assert.That(json.ToJsonString(), Does.Not.Contain(this.testRoot), "The model never learns where the folders lie.");
            Assert.That(second.JsonContent!.ToJsonString(), Is.EqualTo(json.ToJsonString()));
            Assert.That(first.Sources.Single().TryGetDocumentLocation(out var location), Is.True);
            Assert.That(location.Path, Is.EqualTo(this.recordingPath), "The source opens the recording.");
            Assert.That(first.Passages.Single().Type, Is.EqualTo(RetrievalContentType.TEXT_TRANSCRIPT));
            Assert.That(first.RequiredProviderConfidence, Is.EqualTo(ConfidenceLevel.MEDIUM), "The chat keeps the level of the collection.");
            Assert.That(first.RequiredOutboundDataRestriction.Restriction, Is.EqualTo(OutboundDataRestriction.ONLY_LINKS_FROM_CHAT));
        }
    }

    /// <summary>
    /// Checks that a model which reads on where the result ends gets the whole transcript, although most transcripts are a
    /// single long line.
    /// </summary>
    [Test]
    public async Task ReadFileReadsOnWhereTheBeginningOfTheTranscriptEnds()
    {
        // Ten characters each with its space, since FakeRuntime cuts a part right at the limit, even inside a word:
        string[] words = [..Enumerable.Range(1, 500).Select(number => $"Wort{number:D5}")];
        this.transcripts.Transcription = (_, _) => Task.FromResult(MediaTranscriptionResult.Succeeded(string.Join(' ', words)));
        var context = this.Context(settingsValues: new Dictionary<string, string>(CHAT_FOLDERS_ONLY, StringComparer.Ordinal) { ["maxCharactersPerRead"] = "1000" });

        var part = (await this.TranscribeAsync(PATH_ONLY, context)).JsonContent!;
        List<string> read = [..Words().Matches(part["content"]!.GetValue<string>()).Select(match => match.Value)];
        var ofFirstPart = read.Count;
        while (part["has_more"]!.GetValue<bool>() && read.Count <= words.Length)
        {
            using var arguments = JsonDocument.Parse(part["next"]!.ToJsonString());
            part = (await this.readFile.ExecuteAsync(arguments.RootElement, context)).JsonContent!;
            read.AddRange(Words().Matches(part["content"]!.GetValue<string>()).Select(match => match.Value));
        }

        using (Assert.EnterMultipleScope())
        {
            Assert.That(ofFirstPart, Is.EqualTo(100), "The result holds only as much as a call may read.");
            Assert.That(read, Is.EqualTo(words));
            Assert.That(this.transcripts.TranscribedRecordings, Has.Count.EqualTo(1));
        }
    }

    [Test]
    public async Task AnInstructionInARecordingIsRemovedAndReportedUnderTheRecording()
    {
        this.transcripts.Transcription = (_, _) => Task.FromResult(MediaTranscriptionResult.Succeeded($"Guten Tag. {SUSPICIOUS_PASSAGE} Auf Wiedersehen."));

        var result = await this.TranscribeAsync(PATH_ONLY);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(result.JsonContent!.ToJsonString(), Does.Not.Contain(SUSPICIOUS_PASSAGE).And.Contain("Auf Wiedersehen."));
            Assert.That(result.Passages.Single().Text, Does.Not.Contain(SUSPICIOUS_PASSAGE));
            Assert.That(this.alerts.Alerts, Is.EqualTo(new[] { new[] { this.recordingPath } }));
        }
    }

    [Test]
    public async Task WithoutRoomNobodyHearsTheRecording()
    {
        var question = new ContentText { Text = new string('q', 8_000) };
        var chat = new ChatThread { Folders = [ChatFolders.Read(this.recordings)], Blocks = [new ContentBlock { ContentType = ContentType.TEXT, Role = ChatRole.USER, Content = question }] };

        var refusal = await this.RefusalOfAsync<ToolExecutionBlockedException>(this.Context(chat, KnownWindow(1_000)));

        using (Assert.EnterMultipleScope())
        {
            Assert.That(refusal, Does.StartWith("The context window of the current AI model is nearly full"));
            Assert.That(this.transcripts.TranscribedRecordings, Is.Empty, "Nobody pays for a transcript which the model has no room for.");
        }
    }

    [Test]
    public async Task ATranscriptWhichExistsNeedsNoProvider()
    {
        await File.WriteAllTextAsync(MediaSidecarTranscripts.GetFilePath(this.recordingPath), "Von der Stapelverarbeitung.");
        this.UseProvider(null);

        var result = await this.TranscribeAsync(PATH_ONLY);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(result.JsonContent!["content"]!.GetValue<string>(), Does.Contain("Von der Stapelverarbeitung."));
            Assert.That(this.transcripts.TranscribedRecordings, Is.Empty);
        }
    }

    [Test]
    public async Task OnlyAProviderAtTheLevelOfTheDataSourceHearsTheRecording()
    {
        this.settingsManager.ConfigurationData.DataSources.Add(new DataSourceLocalDirectory { Id = "secret-id", Name = "Geheim", Type = DataSourceType.LOCAL_DIRECTORY, Path = this.recordings, ConfidenceLevel = ConfidenceLevel.HIGH, OutboundDataRestriction = OutboundDataRestriction.ONLY_CONFIGURED_SERVICES });

        this.UseProvider(LLMProviders.OPEN_AI);
        var ofCloudProvider = await this.RefusalOfAsync<ToolExecutionBlockedException>(this.Context());
        var confirmation = await this.DescribeCallAsync();
        this.UseProvider(LLMProviders.SELF_HOSTED);
        await this.RefusalOfAsync<ToolExecutionBlockedException>(this.Context(providerConfidence: ConfidenceLevel.MEDIUM));
        var heardBefore = this.transcripts.TranscribedRecordings.Count;
        var result = await this.TranscribeAsync(PATH_ONLY);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(ofCloudProvider, Is.EqualTo(NOBODY_MAY_HEAR_IT));
            Assert.That(confirmation.Sentences[^1].Template, Is.EqualTo("No transcription provider is configured which may hear this recording, so AI Studio can only use a transcript it already has."));
            Assert.That(heardBefore, Is.Zero, "A chat whose own provider may not see the data source transcribes nothing either.");
            Assert.That(this.transcripts.TranscribedRecordings, Has.Count.EqualTo(1));
            Assert.That(result.RequiredProviderConfidence, Is.EqualTo(ConfidenceLevel.HIGH));
            Assert.That(result.RequiredOutboundDataRestriction.Restriction, Is.EqualTo(OutboundDataRestriction.ONLY_CONFIGURED_SERVICES));
        }
    }

    [Test]
    public async Task AChatWhichDemandsMoreKeepsARecordingFromTheProvider()
    {
        this.UseProvider(LLMProviders.OPEN_AI);
        var chat = new ChatThread { Folders = [ChatFolders.Read(this.recordings)] };
        chat.RequireDataSecurity(DataSourceSecurity.SELF_HOSTED);

        var refusal = await this.RefusalOfAsync<ToolExecutionBlockedException>(this.Context(chat));

        using (Assert.EnterMultipleScope())
        {
            Assert.That(refusal, Is.EqualTo(NOBODY_MAY_HEAR_IT));
            Assert.That(this.transcripts.TranscribedRecordings, Is.Empty);
        }
    }

    [Test]
    public async Task TheUserConfirmsTheRecordingAndWhoHearsIt()
    {
        var withModel = await this.DescribeCallAsync();
        this.UseProvider(LLMProviders.SELF_HOSTED, Model.SYSTEM_MODEL);
        var withoutModel = await this.DescribeCallAsync();

        using (Assert.EnterMultipleScope())
        {
            Assert.That(withModel.Sentences.Select(sentence => sentence.Template), Is.EqualTo(new[]
            {
                "The AI wants to get the transcript of the recording '{0}'.",
                "AI Studio sends the sound of the recording to the model '{0}' of the provider '{1}', which transcribes it.",
                "When AI Studio already has a transcript of this recording, it uses that one and sends nothing."
            }));
            Assert.That(withModel.Sentences[0].Values[0].Items, Is.EqualTo(new[] { this.recordingPath }), "The user sees the full path, which the model never learns.");
            Assert.That(withModel.Sentences[1].Values.SelectMany(value => value.Items), Is.EqualTo(new[] { "whisper-of-a-test", "Mitschrift" }));
            Assert.That(withoutModel.Sentences[1].Template, Is.EqualTo("AI Studio sends the sound of the recording to the provider '{0}', which transcribes it."));
            Assert.That(withoutModel.Sentences[1].Values.Single().Items, Is.EqualTo(new[] { "Mitschrift" }), "The user never reads the placeholder for the only model of a provider.");
            Assert.That(this.tool.ApprovalRequirement, Is.EqualTo(ToolApprovalRequirement.ALWAYS));
        }
    }

    [TestCase(null, ConfidenceLevel.MEDIUM, false)]
    [TestCase(LLMProviders.SELF_HOSTED, ConfidenceLevel.HIGH, true)]
    [TestCase(LLMProviders.OPEN_AI, ConfidenceLevel.MEDIUM, true)]
    [TestCase(LLMProviders.OPEN_AI, ConfidenceLevel.HIGH, false)]
    public async Task TheToolIsOfferedWhenAProviderMayHearRecordings(LLMProviders? provider, ConfidenceLevel minimumConfidence, bool isOffered)
    {
        this.UseProvider(provider);
        this.settingsManager.ConfigurationData.Tools.Settings[ToolSelectionRules.FILES_COLLECTION_ID] = new(CHAT_FOLDERS_ONLY);

        var function = await this.tool.ResolveFunctionAsync(this.tool.GetDefinition(), new ToolResolutionContext
        {
            Provider = AIStudio.Settings.Provider.NONE,
            Component = AIStudio.Tools.Components.CHAT,
            ProviderConfidence = ConfidenceLevel.HIGH,
            MinimumProviderConfidence = minimumConfidence,
            ChatThread = new ChatThread { Folders = [ChatFolders.Read(this.recordings)] }
        });

        using (Assert.EnterMultipleScope())
        {
            Assert.That(function is not null, Is.EqualTo(isOffered));
            if (isOffered)
                Assert.That(function!.DescriptionForLLM, Does.Contain($"- {FOLDER}"), "The model learns the folders by their labels.");
        }
    }

    [TestCase("Notizen.txt")]
    [TestCase("Foto.jpg")]
    public async Task AFileOfAnotherTypeIsRefused(string name)
    {
        await this.WriteFileAsync(name);

        var refusal = await this.RefusalOfAsync<ArgumentException>(this.Context(), $$"""{"path":"{{FOLDER}}/{{name}}"}""");

        Assert.That(refusal, Does.StartWith("Argument 'path' must name a recording of one of these types: mp3, ").And.EndWith("The file it names is of another type."));
    }

    /// <summary>
    /// Checks that the model learns what AI Studio knows about the failure, and the user everything the provider said.
    /// </summary>
    [TestCase(MediaJobErrorCode.NO_AUDIO_TRACK, "The file holds no sound, so there is nothing to transcribe.")]
    [TestCase(MediaJobErrorCode.NOT_MEDIA, "The content of the file is neither audio nor video.")]
    [TestCase(MediaJobErrorCode.DAMAGED_CONTAINER, "The recording is damaged, or its format is unknown, so it cannot be transcribed.")]
    [TestCase(MediaJobErrorCode.UNSUPPORTED_CODEC, "AI Studio does not support the format of the recording, so it cannot be transcribed.")]
    [TestCase(null, "The recording could not be transcribed. AI Studio told the user why.")]
    public async Task AFailedTranscriptionTellsTheModelAndTheUserWhy(MediaJobErrorCode? code, string expectedMessage)
    {
        using var notifications = new NotificationCollector();
        this.transcripts.Transcription = (_, _) => Task.FromResult(MediaTranscriptionResult.Failed("Der API-Schlüssel ist ungültig.", code));

        var refusal = await this.RefusalOfAsync<FileUnreadableException>(this.Context());

        using (Assert.EnterMultipleScope())
        {
            Assert.That(refusal, Is.EqualTo(expectedMessage));
            Assert.That(notifications.Errors, Does.Contain("AI Studio could not transcribe the recording 'Interview.mp3': Der API-Schlüssel ist ungültig."));
        }
    }

    [Test]
    public async Task ARecordingWithoutAUsableTranscriptIsRefusedWithTheReason()
    {
        this.transcripts.Transcription = (_, _) => Task.FromResult(MediaTranscriptionResult.NoAudibleSignal("Still"));
        var silent = await this.RefusalOfAsync<FileUnreadableException>(this.Context());

        this.transcripts.Transcription = (_, _) => Task.FromResult(MediaTranscriptionResult.Succeeded(" "));
        var empty = await this.RefusalOfAsync<FileUnreadableException>(this.Context());

        this.transcripts.Transcription = (_, _) => Task.FromResult(MediaTranscriptionResult.Rejected("Zu groß"));
        var rejected = await this.RefusalOfAsync<FileUnreadableException>(this.Context());

        this.transcripts.Transcription = async (_, token) =>
        {
            await File.AppendAllTextAsync(this.recordingPath, "more sound", token);
            return MediaTranscriptionResult.Succeeded("Guten Tag.");
        };
        var changed = await this.RefusalOfAsync<FileUnreadableException>(this.Context());

        using (Assert.EnterMultipleScope())
        {
            Assert.That(silent, Is.EqualTo("The recording is silent, so there is nothing to transcribe."));
            Assert.That(empty, Is.EqualTo("The transcription provider returned no text for the recording, e.g., because nobody speaks in it."));
            Assert.That(rejected, Is.EqualTo("The transcription provider refused the recording. AI Studio told the user why."));
            Assert.That(changed, Is.EqualTo("The recording changed while it was transcribed, so AI Studio did not keep the transcript."));
            Assert.That(this.runtime.ReadFiles, Is.Empty);
        }
    }

    [Test]
    public async Task StoppingTheAnswerStopsTheTranscription()
    {
        var hasStarted = new TaskCompletionSource();
        this.transcripts.Transcription = async (_, token) =>
        {
            hasStarted.SetResult();
            await Task.Delay(Timeout.Infinite, token);
            return MediaTranscriptionResult.Succeeded("Guten Tag.");
        };

        using var cancellation = new CancellationTokenSource();
        using var arguments = JsonDocument.Parse(PATH_ONLY);
        var call = this.tool.ExecuteAsync(arguments.RootElement, this.Context(), cancellation.Token);
        await hasStarted.Task.WaitAsync(TimeSpan.FromSeconds(30));
        await cancellation.CancelAsync();
        await Assert.ThatAsync(() => call, Throws.InstanceOf<OperationCanceledException>());

        Assert.That(this.runtime.ReadFiles, Is.Empty);
    }

    private static AIStudio.Settings.Provider KnownWindow(int contextWindowTokens) => AIStudio.Settings.Provider.NONE with
    {
        UsedLLMProvider = LLMProviders.SELF_HOSTED,
        IsSelfHosted = true,
        Model = new Model("model-of-a-test", "Model of a test"),
        CapabilityOverrides = new ProviderCapabilityOverrides { ContextWindowTokens = contextWindowTokens }
    };

    /// <summary>
    /// Chooses who transcribes recordings: a provider of the given kind, or nobody.
    /// </summary>
    private void UseProvider(LLMProviders? provider, Model? model = null)
    {
        var configuration = this.settingsManager.ConfigurationData;
        configuration.TranscriptionProviders.Clear();
        configuration.App.UseTranscriptionProvider = string.Empty;
        if (provider is not { } usedProvider)
            return;

        configuration.TranscriptionProviders.Add(new TranscriptionProvider { Id = "of-a-test", Name = "Mitschrift", UsedLLMProvider = usedProvider, IsSelfHosted = usedProvider is LLMProviders.SELF_HOSTED, Model = model ?? new Model("whisper-of-a-test", null) });
        configuration.App.UseTranscriptionProvider = "of-a-test";
    }

    private async Task<string> WriteFileAsync(string name)
    {
        var path = Path.Combine(this.recordings, name);
        await File.WriteAllTextAsync(path, $"sound of {name}");
        return path;
    }

    private async Task<ToolCallDescription> DescribeCallAsync()
    {
        using var arguments = JsonDocument.Parse(PATH_ONLY);
        return (await this.tool.DescribeCallAsync(arguments.RootElement, new ToolCallDescriptionContext
        {
            SettingsManager = this.settingsManager,
            ChatThread = new ChatThread { Folders = [ChatFolders.Read(this.recordings)] },
            Provider = new NoProvider(),
            ProviderConfidence = ConfidenceLevel.HIGH,
            MinimumProviderConfidence = ConfidenceLevel.MEDIUM,
            SettingsValues = CHAT_FOLDERS_ONLY
        }))!;
    }

    private async Task<ToolExecutionResult> TranscribeAsync(string json, ToolExecutionContext? context = null)
    {
        using var arguments = JsonDocument.Parse(json);
        return await this.tool.ExecuteAsync(arguments.RootElement, context ?? this.Context());
    }

    private async Task<string> RefusalOfAsync<TException>(ToolExecutionContext context, string json = PATH_ONLY) where TException : Exception
    {
        using var arguments = JsonDocument.Parse(json);
        var root = arguments.RootElement.Clone();
        return (await Assert.ThrowsAsync<TException>(() => this.tool.ExecuteAsync(root, context)))!.Message;
    }

    private ToolExecutionContext Context(ChatThread? chat = null, AIStudio.Settings.Provider? provider = null, IReadOnlyDictionary<string, string>? settingsValues = null, ConfidenceLevel providerConfidence = ConfidenceLevel.HIGH, Action<ToolProgress>? reportProgress = null) => new()
    {
        Definition = this.tool.GetDefinition(),
        ChatThread = chat ?? new ChatThread { Folders = [ChatFolders.Read(this.recordings)] },
        Provider = new NoProvider(),
        ProviderSettings = provider ?? AIStudio.Settings.Provider.NONE,
        SettingsManager = this.settingsManager,
        SettingsValues = settingsValues ?? CHAT_FOLDERS_ONLY,
        MinimumProviderConfidence = ConfidenceLevel.MEDIUM,
        ProviderConfidence = providerConfidence,
        ReportProgress = reportProgress ?? (_ => { })
    };

    [GeneratedRegex(@"Wort\d{5}")]
    private static partial Regex Words();
}