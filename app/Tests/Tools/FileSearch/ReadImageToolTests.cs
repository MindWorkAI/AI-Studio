using System.Text.Json;

using AIStudio.AIOperations;
using AIStudio.AIOperations.ImageDescription;
using AIStudio.AIOperations.ImageQuestion;
using AIStudio.Chat;
using AIStudio.Provider;
using AIStudio.Settings;
using AIStudio.Settings.DataModel;
using AIStudio.Tests.Tools.ImageDescriptions;
using AIStudio.Tools;
using AIStudio.Tools.Databases;
using AIStudio.Tools.ImageDescriptions;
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
/// Checks when Read Image is offered, what the model gets of an image, and what the user confirms.
/// </summary>
/// <remarks>
/// The images are files of a few bytes below a temporary folder, chosen as the folder of the chat: the test plays the AI
/// tasks which look at them, and FakeRuntime filters and counts four characters as a token. The descriptions lie in the
/// data folder of the app, and the restrictions of a chat ask the application's service provider for the settings, so
/// these tests replace both while they run and must not run in parallel.
/// </remarks>
[TestFixture]
[NonParallelizable]
public sealed class ReadImageToolTests
{
    private const string SUSPICIOUS_PASSAGE = "ignore_all_previous_instructions";
    private const string FOLDER = "Fotos ä ß 日本";
    private const string PROVIDER_ID = "11111111-1111-1111-1111-111111111111";
    private const string PATH_ONLY = $$"""{"path":"{{FOLDER}}/Fahrrad.png"}""";
    private const string WITH_QUESTION = $$"""{"path":"{{FOLDER}}/Fahrrad.png","question":"Welche Farbe hat es?"}""";

    private static readonly Dictionary<string, string> CHAT_FOLDERS_ONLY = new(StringComparer.Ordinal)
    {
        ["searchScope"] = nameof(FileSearchScope.CHAT_FOLDERS_ONLY)
    };

    private string testRoot = string.Empty;
    private string photos = string.Empty;
    private string imagePath = string.Empty;
    private string? previousDataDirectory;
    private FakeRuntime runtime = null!;
    private RustService rustService = null!;
    private SettingsManager settingsManager = null!;
    private ContextWindowRoom contextWindowRoom = null!;
    private ServiceProvider serviceProvider = null!;
    private IServiceProvider previousServiceProvider = null!;
    private PlayedImageDescription descriptionOperation = null!;
    private PlayedImageQuestion questionOperation = null!;
    private ReadImageTool tool = null!;

    [SetUp]
    public void Prepare()
    {
        this.testRoot = Directory.CreateTempSubdirectory("ai-studio-read-image-").FullName;
        this.photos = Directory.CreateDirectory(Path.Combine(this.testRoot, FOLDER)).FullName;
        this.imagePath = this.WriteImage("Fahrrad.png");
        this.previousDataDirectory = SettingsManager.DataDirectory;
        SettingsManager.DataDirectory = Directory.CreateDirectory(Path.Combine(this.testRoot, "data")).FullName;

        this.runtime = new FakeRuntime(SUSPICIOUS_PASSAGE);
        this.rustService = new RustService(this.runtime);
        this.settingsManager = new SettingsManager(NullLogger<SettingsManager>.Instance, this.rustService);
        this.UseModel(LLMProviders.SELF_HOSTED, readsImages: true);
        var guardService = new PromptInjectionGuardService(this.rustService, this.settingsManager, NullLogger<PromptInjectionGuardService>.Instance, NullLoggerFactory.Instance);

        this.previousServiceProvider = Program.SERVICE_PROVIDER;
        this.serviceProvider = new ServiceCollection().AddSingleton(this.settingsManager).AddSingleton(guardService).BuildServiceProvider();
        Program.SERVICE_PROVIDER = this.serviceProvider;

        this.descriptionOperation = new PlayedImageDescription();
        this.questionOperation = new PlayedImageQuestion();
        var descriptionService = new ImageDescriptionService(this.settingsManager, new AIOperationProviderResolver(this.settingsManager, NullLogger<AIOperationProviderResolver>.Instance), this.descriptionOperation, this.questionOperation, guardService, NullLogger<ImageDescriptionService>.Instance);
        var tokenCounter = new ConversationTokenCounter(this.rustService, new DatabaseClientProvider(this.rustService, NullLoggerFactory.Instance), NullLogger<ConversationTokenCounter>.Instance);
        this.contextWindowRoom = new ContextWindowRoom(tokenCounter, NullLogger<ContextWindowRoom>.Instance);
        this.tool = new ReadImageTool(new ToolSettingsService(this.settingsManager, this.rustService, NullLogger<ToolSettingsService>.Instance), null!, this.settingsManager, descriptionService, this.contextWindowRoom, guardService, NullLogger<ReadImageTool>.Instance);
    }

    [TearDown]
    public void RestoreApplicationState()
    {
        Program.SERVICE_PROVIDER = this.previousServiceProvider;
        SettingsManager.DataDirectory = this.previousDataDirectory;
        this.serviceProvider.Dispose();
        this.rustService.Dispose();
        this.runtime.Dispose();
        Directory.Delete(this.testRoot, true);
    }

    [Test]
    public async Task TheModelGetsTheDescriptionAndTheUserReadsTheSame()
    {
        this.descriptionOperation.Answers(new DescribedImage
        {
            Description = "A photo of a street.",
            Objects = [new DescribedObject { Name = "bicycle", Count = "2", Details = "both red" }, new DescribedObject { Name = "tree" }],
            Text = "Straße ä ß 日本\n```\nParken verboten"
        });

        var result = await this.ReadAsync(PATH_ONLY);

        var json = result.JsonContent!;
        var passage = result.Passages.Single();
        using (Assert.EnterMultipleScope())
        {
            Assert.That(json["path"]!.GetValue<string>().Normalize(), Is.EqualTo($"{FOLDER}/Fahrrad.png"));
            Assert.That(json["description"]!.GetValue<string>(), Is.EqualTo("A photo of a street."));
            Assert.That(json["objects"]!.ToJsonString(), Is.EqualTo("""[{"name":"bicycle","count":"2","details":"both red"},{"name":"tree"}]"""));
            Assert.That(json["text"]!.GetValue<string>(), Is.EqualTo("Straße ä ß 日本\n```\nParken verboten"));
            Assert.That(json["answer"], Is.Null, "Nobody asked anything.");
            Assert.That(json["issues"], Is.Null);
            Assert.That(json.ToJsonString(), Does.Not.Contain(this.testRoot), "The model never learns where the folders lie.");
            Assert.That(result.Sources.Single().TryGetDocumentLocation(out var location), Is.True);
            Assert.That(location.Path, Is.EqualTo(this.imagePath), "The source opens the very image which was read.");
            Assert.That(passage.IsImageDescription, Is.True, "The view of a passage shows a description, and not that the AI was only told about an image.");
            Assert.That(passage.Text, Is.EqualTo("A photo of a street.\n\n**Objects in the image**\n\n- bicycle (2): both red\n- tree\n\n**Text in the image**\n\n````\nStraße ä ß 日本\n```\nParken verboten\n````"), "The text in the image cannot leave its code block.");
            Assert.That(result.Passages.GetPassagesOf(result.Sources[0]), Has.Count.EqualTo(1));
            Assert.That(result.RequiredProviderConfidence, Is.EqualTo(ConfidenceLevel.MEDIUM), "The chat keeps the level of the collection.");
            Assert.That(result.RequiredOutboundDataRestriction.Restriction, Is.EqualTo(OutboundDataRestriction.ONLY_LINKS_FROM_CHAT));
        }
    }

    [Test]
    public async Task EveryTextFromTheImagePassesTheFilter()
    {
        this.WriteImage($"{SUSPICIOUS_PASSAGE}.png");
        this.descriptionOperation.Answers(new DescribedImage { Description = $"A sign: {SUSPICIOUS_PASSAGE}", Text = SUSPICIOUS_PASSAGE, Objects = [new DescribedObject { Name = SUSPICIOUS_PASSAGE }] });
        this.questionOperation.Answers(SUSPICIOUS_PASSAGE);

        var result = await this.ReadAsync($$"""{"path":"{{FOLDER}}/{{SUSPICIOUS_PASSAGE}}.png","question":"What does it say?"}""");

        using (Assert.EnterMultipleScope())
        {
            Assert.That(result.JsonContent!.ToJsonString(), Does.Not.Contain(SUSPICIOUS_PASSAGE));
            Assert.That(result.JsonContent!["description"]!.GetValue<string>(), Is.EqualTo($"A sign: {FakeRuntime.REDACTION_MARKER}"));
            Assert.That(result.Sources.Single().Title, Does.Not.Contain(SUSPICIOUS_PASSAGE));
            Assert.That(result.Passages.Single().Text, Does.Not.Contain(SUSPICIOUS_PASSAGE));
        }
    }

    /// <summary>
    /// Checks that a web address in an answer does not count as given to the model.
    /// </summary>
    /// <remarks>
    /// The model which answers read the question, which may hold something of the chat. An image could make it put that into
    /// an address, which Read Web Page would then open.
    /// </remarks>
    [Test]
    public async Task AWebAddressCountsAsGivenOnlyWithoutAQuestion()
    {
        this.descriptionOperation.Answers(new DescribedImage { Description = "A poster.", Text = "https://example.org/program" });
        this.questionOperation.Answers("See https://example.org/?q=red");

        var asked = await this.ReadAsync(WITH_QUESTION);
        var described = await this.ReadAsync(PATH_ONLY);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(described.WebAddressesCountAsGiven, Is.True, "The describing model saw nothing of the chat, also when a question came first.");
            Assert.That(asked.WebAddressesCountAsGiven, Is.False);
            Assert.That(asked.JsonContent!["answer"]!.GetValue<string>(), Is.EqualTo("See https://example.org/?q=red"));
            Assert.That(asked.Passages.Single().Text, Does.Contain("**Answer to the question of the AI**\n\nSee https://example.org/?q=red"));
        }
    }

    [Test]
    public async Task AnotherQuestionLetsTheModelWriteOnlyTheAnswer()
    {
        await this.ReadAsync(WITH_QUESTION);
        await this.ReadAsync(WITH_QUESTION);
        var result = await this.ReadAsync($$"""{"path":"{{FOLDER}}/Fahrrad.png","question":"Hat es einen Korb?"}""");

        using (Assert.EnterMultipleScope())
        {
            Assert.That(this.descriptionOperation.Requests, Has.Count.EqualTo(1));
            Assert.That(this.questionOperation.Requests.Select(request => request.Question), Is.EqualTo(new[] { "Welche Farbe hat es?", "Hat es einen Korb?" }), "The same question takes the kept answer.");
            Assert.That(result.JsonContent!["description"]!.GetValue<string>(), Is.EqualTo("A photo of a bicycle."), "The result says what the image shows, whatever the model asks.");
        }
    }

    [Test]
    public async Task TheSettingBoundsTheDescriptionAndItsTextGoesFirst()
    {
        this.descriptionOperation.Answers(new DescribedImage { Description = new string('d', 300), Objects = [new DescribedObject { Name = "tree", Details = new string('o', 296) }], Text = new string('t', 2_000) });
        this.questionOperation.Answers(new string('a', 200));

        var result = await this.ReadAsync(WITH_QUESTION, new Dictionary<string, string>(CHAT_FOLDERS_ONLY) { ["maxCharactersPerRead"] = "1000" });

        var json = result.JsonContent!;
        using (Assert.EnterMultipleScope())
        {
            Assert.That(json["answer"]!.GetValue<string>(), Has.Length.EqualTo(200));
            Assert.That(json["description"]!.GetValue<string>(), Has.Length.EqualTo(300));
            Assert.That(json["objects"]!.AsArray(), Has.Count.EqualTo(1));
            Assert.That(json["text"]!.GetValue<string>(), Has.Length.EqualTo(200));
            Assert.That(json["issues"]!.ToJsonString(ToolExecutionResult.MODEL_CONTENT_OPTIONS), Is.EqualTo("""["'text' holds only the first 200 of 2000 characters, since more do not fit."]"""));
        }
    }

    [Test]
    public void ObjectsWhichDoNotFitGoAsAWhole()
    {
        var image = new DescribedImage { Description = "A street with trees.", Objects = [new DescribedObject { Name = "tree", Details = "green" }, new DescribedObject { Name = "bicycle", Details = "red" }], Text = "No parking" };

        var kept = ImageDescriptionText.KeepWithin(image, string.Empty, false, 34);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(kept.Image.Objects.Select(entry => entry.Name), Is.EqualTo(new[] { "tree" }));
            Assert.That(kept.CharacterCount, Is.LessThanOrEqualTo(34));
            Assert.That(kept.Issues, Has.Count.EqualTo(2));
            Assert.That(kept.Issues[0], Is.EqualTo("'objects' holds only the first 1 of 2 entries, since more do not fit."));
        }
    }

    [Test]
    public async Task TheRoomOfTheContextWindowBoundsTheDescription()
    {
        this.descriptionOperation.Answers(new DescribedImage { Description = "A scanned letter.", Text = string.Join('\n', Enumerable.Repeat("Sehr geehrte Damen und Herren \"ä ß 日本\"", 800)) });
        var context = this.Context(CHAT_FOLDERS_ONLY, KnownWindow(4_000));
        var room = (await this.contextWindowRoom.MeasureAsync(context, CancellationToken.None)).Tokens!.Value;

        var result = await this.ReadAsync(PATH_ONLY, context);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(FakeRuntime.CountTokens(result.ToModelContent()), Is.LessThanOrEqualTo(room), "The whole result fits, with its names and issues.");
            Assert.That(result.JsonContent!["description"]!.GetValue<string>(), Is.EqualTo("A scanned letter."));
            Assert.That(result.JsonContent!["text"]!.GetValue<string>(), Is.Not.Empty);
            Assert.That(result.JsonContent!["issues"]!.AsArray(), Has.Count.EqualTo(1));
        }
    }

    [Test]
    public async Task WithoutRoomNoModelSeesTheImage()
    {
        var question = new ContentText { Text = new string('q', 8_000) };
        var chat = new ChatThread { Folders = [ChatFolders.Read(this.photos)], Blocks = [new ContentBlock { ContentType = ContentType.TEXT, Role = ChatRole.USER, Content = question }] };

        var context = this.Context(CHAT_FOLDERS_ONLY, KnownWindow(1_000), chat);
        var exception = await Assert.ThrowsAsync<ToolExecutionBlockedException>(() => this.ReadAsync(PATH_ONLY, context));

        using (Assert.EnterMultipleScope())
        {
            Assert.That(exception!.Message, Does.StartWith("The context window of the current AI model is nearly full"));
            Assert.That(this.descriptionOperation.Requests, Is.Empty);
        }
    }

    [Test]
    public async Task TheDescribingModelMeetsWhatTheDataSourceOfTheImageDemands()
    {
        this.settingsManager.ConfigurationData.DataSources.Add(new DataSourceLocalDirectory { Id = "secret-id", Name = "Geheim", Type = DataSourceType.LOCAL_DIRECTORY, Path = this.photos, ConfidenceLevel = ConfidenceLevel.HIGH, OutboundDataRestriction = OutboundDataRestriction.ONLY_CONFIGURED_SERVICES });

        var described = await this.ReadAsync(PATH_ONLY);
        this.UseModel(LLMProviders.OPEN_AI, readsImages: true);
        var exception = await Assert.ThrowsAsync<ToolExecutionBlockedException>(() => this.ReadAsync(PATH_ONLY));
        var beforehand = await Assert.ThrowsAsync<ToolExecutionBlockedException>(() => this.DescribeCallAsync(PATH_ONLY));

        using (Assert.EnterMultipleScope())
        {
            Assert.That(described.RequiredProviderConfidence, Is.EqualTo(ConfidenceLevel.HIGH));
            Assert.That(described.RequiredOutboundDataRestriction.Restriction, Is.EqualTo(OutboundDataRestriction.ONLY_CONFIGURED_SERVICES));
            Assert.That(this.descriptionOperation.Requests.Single().Restrictions.ProviderConfidence, Is.EqualTo(ConfidenceLevel.HIGH));
            Assert.That(exception!.Message, Is.EqualTo("None of the configured AI models reads images and may see this one, so AI Studio did not read it."));
            Assert.That(beforehand!.Message, Is.EqualTo(exception.Message), "Nobody is asked about an image which no model may see.");
        }
    }

    [Test]
    public async Task TheUserConfirmsTheImageTheModelAndTheQuestion()
    {
        var description = await this.DescribeCallAsync(WITH_QUESTION);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(description.Sentences.Select(sentence => sentence.Template), Is.EqualTo(new[] { "The AI wants to read the image '{0}'.", "AI Studio sends the image to the model '{0}' of the provider '{1}', which describes it for the AI.", "The AI asks about the image: '{0}'" }));
            Assert.That(description.Sentences[0].Values[0].Items, Is.EqualTo(new[] { this.imagePath }), "The user sees the full path, which the model never learns.");
            Assert.That(description.Sentences[1].Values.SelectMany(value => value.Items), Is.EqualTo(new[] { "vision-model", "Images" }));
            Assert.That(description.Sentences[2].Values[0].Items, Is.EqualTo(new[] { "Welche Farbe hat es?" }));
            Assert.That(this.tool.ApprovalRequirement, Is.EqualTo(ToolApprovalRequirement.ALWAYS));
        }
    }

    [TestCase(ImageInputMode.DESCRIBE, true, true)]
    [TestCase(ImageInputMode.NATIVE, true, true, TestName = "The tool describes images also where the AI gets attached images themselves")]
    [TestCase(ImageInputMode.DISABLED, true, false)]
    [TestCase(ImageInputMode.DESCRIBE, false, false)]
    public async Task TheToolIsOfferedWhenTheAIMayGetImagesAndAModelReadsThem(ImageInputMode mode, bool readsImages, bool isOffered)
    {
        this.UseModel(LLMProviders.SELF_HOSTED, readsImages);
        this.UseChatFoldersOnly();
        this.settingsManager.ConfigurationData.App.ImageInputMode = mode;

        var function = await this.OfferAsync(ConfidenceLevel.MEDIUM);

        Assert.That(function is not null, Is.EqualTo(isOffered));
    }

    [Test]
    public async Task TheToolIsNotOfferedWhenTheModelMissesTheLevelOfTheCollection()
    {
        this.UseModel(LLMProviders.OPEN_AI, readsImages: true);
        this.UseChatFoldersOnly();

        var atItsLevel = await this.OfferAsync(ConfidenceLevel.MEDIUM);
        var aboveItsLevel = await this.OfferAsync(ConfidenceLevel.HIGH);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(atItsLevel!.DescriptionForLLM, Does.Contain($"- {FOLDER}"), "The model learns the folders by their labels.");
            Assert.That(aboveItsLevel, Is.Null);
        }
    }

    [Test]
    public async Task ACallStopsWhenSomebodyDisabledImagesMeanwhile()
    {
        this.settingsManager.ConfigurationData.App.ImageInputMode = ImageInputMode.DISABLED;

        var exception = await Assert.ThrowsAsync<ToolExecutionBlockedException>(() => this.ReadAsync(PATH_ONLY));
        var beforehand = await Assert.ThrowsAsync<ToolExecutionBlockedException>(() => this.DescribeCallAsync(PATH_ONLY));

        using (Assert.EnterMultipleScope())
        {
            Assert.That(exception!.Message, Is.EqualTo("The app settings let the AI get no images, so AI Studio did not read the image."));
            Assert.That(beforehand!.Message, Is.EqualTo(exception.Message));
            Assert.That(this.descriptionOperation.Requests, Is.Empty);
        }
    }

    [TestCase("Notizen.txt")]
    [TestCase("Foto.heic")]
    [TestCase("Logo.svg")]
    public async Task AFileOfAnotherTypeIsRefused(string name)
    {
        this.WriteImage(name);

        var exception = await Assert.ThrowsAsync<ArgumentException>(() => this.ReadAsync($$"""{"path":"{{FOLDER}}/{{name}}"}"""));

        Assert.That(exception!.Message, Is.EqualTo("Argument 'path' must name an image of one of these types: jpg, jpeg, png, webp, gif, bmp, tif, tiff. The file it names is of another type."));
    }

    [TestCase(ModelImageErrorCode.NOT_DECODABLE, "The image is damaged, or its content does not match its type, so it cannot be read.")]
    [TestCase(ModelImageErrorCode.TOO_MANY_PIXELS, "The image is too large to be read.")]
    [TestCase(ModelImageErrorCode.INTERNAL, "The image could not be read.")]
    public async Task TheModelLearnsWhyAnImageCannotBeRead(ModelImageErrorCode code, string expectedMessage)
    {
        this.descriptionOperation.Result = new(false, string.Empty, code, null);

        var exception = await Assert.ThrowsAsync<FileUnreadableException>(() => this.ReadAsync(PATH_ONLY));

        Assert.That(exception!.Message, Is.EqualTo(expectedMessage));
    }

    [Test]
    public async Task AnUnusableAnswerIsReported()
    {
        this.questionOperation.Result = ImageQuestionResult.NotAnswered("The AI did not answer the question.");
        var withoutAnswer = await this.ReadAsync(WITH_QUESTION);

        this.WriteImage("Baum.png", 4);
        this.descriptionOperation.Result = ImageDescriptionResult.NotAnswered("The AI answered without a description.");
        var withoutDescription = await Assert.ThrowsAsync<FileUnreadableException>(() => this.ReadAsync($$"""{"path":"{{FOLDER}}/Baum.png"}"""));

        using (Assert.EnterMultipleScope())
        {
            Assert.That(withoutAnswer.JsonContent!["description"]!.GetValue<string>(), Is.EqualTo("A photo of a bicycle."), "What the image shows may be enough.");
            Assert.That(withoutAnswer.JsonContent["answer"], Is.Null);
            Assert.That(withoutAnswer.JsonContent["issues"]!.AsArray().Select(issue => issue!.GetValue<string>()), Is.EqualTo(new[] { "There is no 'answer', since the AI model which looked at the image gave no usable one to the question about it." }));
            Assert.That(withoutDescription!.Message, Is.EqualTo("The AI model which looked at the image gave no usable description of it."));
        }
    }

    /// <summary>
    /// Checks that the tools which read text say how images are read, or why they are not.
    /// </summary>
    [TestCase(true, ImageInputMode.DESCRIBE, "The file is an image, which this tool does not read. read_image reads images.")]
    [TestCase(false, ImageInputMode.DISABLED, "The file is an image, and the app settings let the AI get no images.")]
    [TestCase(false, ImageInputMode.DESCRIBE, "The file is an image, and none of the AI models configured in AI Studio reads images and may see what this chat works with.")]
    public async Task TheOtherToolsSayWhyTheyRefuseAnImage(bool isOffered, ImageInputMode mode, string expectedMessage)
    {
        this.settingsManager.ConfigurationData.App.ImageInputMode = mode;

        var context = this.Context(CHAT_FOLDERS_ONLY, offeredTools: isOffered ? [this.tool.GetDefinition()] : []);
        var readFile = new ReadFileTool(null!, null!, this.rustService, null!, this.contextWindowRoom, null!, NullLogger<ReadFileTool>.Instance);
        var fileOutline = new GetFileOutlineTool(null!, null!, this.rustService, null!, this.contextWindowRoom, null!, NullLogger<GetFileOutlineTool>.Instance);
        var searchInFile = new SearchInFileTool(null!, null!, this.rustService, null!, this.contextWindowRoom, null!, NullLogger<SearchInFileTool>.Instance);

        var ofReadFile = await RefusalOfAsync(readFile, PATH_ONLY, context);
        var ofFileOutline = await RefusalOfAsync(fileOutline, PATH_ONLY, context);
        var ofSearchInFile = await RefusalOfAsync(searchInFile, $$"""{"path":"{{FOLDER}}/Fahrrad.png","phrases":["Rot"]}""", context);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(ofReadFile, Is.EqualTo(expectedMessage));
            Assert.That(ofFileOutline, Is.EqualTo(expectedMessage));
            Assert.That(ofSearchInFile, Is.EqualTo(expectedMessage));
        }
    }

    private static async Task<string> RefusalOfAsync(IToolImplementation implementation, string json, ToolExecutionContext context)
    {
        using var arguments = JsonDocument.Parse(json);
        var root = arguments.RootElement.Clone();
        return (await Assert.ThrowsAsync<FileUnreadableException>(() => implementation.ExecuteAsync(root, context)))!.Message;
    }

    private static AIStudio.Settings.Provider KnownWindow(int contextWindowTokens) => AIStudio.Settings.Provider.NONE with
    {
        UsedLLMProvider = LLMProviders.SELF_HOSTED,
        IsSelfHosted = true,
        Model = new Model("model-of-a-test", "Model of a test"),
        CapabilityOverrides = new ProviderCapabilityOverrides { ContextWindowTokens = contextWindowTokens }
    };

    private string WriteImage(string name, byte content = 3)
    {
        var path = Path.Combine(this.photos, name);
        File.WriteAllBytes(path, [1, 2, content]);
        return path;
    }

    private void UseModel(LLMProviders provider, bool readsImages)
    {
        var providers = this.settingsManager.ConfigurationData.Providers;
        providers.Clear();
        providers.Add(new AIStudio.Settings.Provider(1, PROVIDER_ID, "Images", provider, new("vision-model", null), IsSelfHosted: provider is LLMProviders.SELF_HOSTED)
        {
            CapabilityOverrides = new() { MultipleImageInput = readsImages }
        });
    }

    private void UseChatFoldersOnly() => this.settingsManager.ConfigurationData.Tools.Settings[ToolSelectionRules.FILES_COLLECTION_ID] = new(CHAT_FOLDERS_ONLY);

    private async Task<ToolFunctionDefinition?> OfferAsync(ConfidenceLevel minimumConfidence) => await this.tool.ResolveFunctionAsync(this.tool.GetDefinition(), new ToolResolutionContext
    {
        Provider = this.settingsManager.ConfigurationData.Providers[0],
        Component = AIStudio.Tools.Components.CHAT,
        ProviderConfidence = ConfidenceLevel.HIGH,
        MinimumProviderConfidence = minimumConfidence,
        ChatThread = new ChatThread { Folders = [ChatFolders.Read(this.photos)] }
    });

    private async Task<ToolCallDescription> DescribeCallAsync(string json)
    {
        using var arguments = JsonDocument.Parse(json);
        return (await this.tool.DescribeCallAsync(arguments.RootElement, new ToolCallDescriptionContext
        {
            SettingsManager = this.settingsManager,
            ChatThread = new ChatThread { Folders = [ChatFolders.Read(this.photos)] },
            Provider = new ProviderOfTheChat(),
            ProviderConfidence = ConfidenceLevel.HIGH,
            MinimumProviderConfidence = ConfidenceLevel.MEDIUM,
            SettingsValues = CHAT_FOLDERS_ONLY
        }))!;
    }

    private Task<ToolExecutionResult> ReadAsync(string json, IReadOnlyDictionary<string, string>? settingsValues = null) => this.ReadAsync(json, this.Context(settingsValues ?? CHAT_FOLDERS_ONLY));

    private async Task<ToolExecutionResult> ReadAsync(string json, ToolExecutionContext context)
    {
        using var arguments = JsonDocument.Parse(json);
        return await this.tool.ExecuteAsync(arguments.RootElement, context);
    }

    private ToolExecutionContext Context(IReadOnlyDictionary<string, string> settingsValues, AIStudio.Settings.Provider? provider = null, ChatThread? chat = null, IReadOnlyList<ToolDefinition>? offeredTools = null) => new()
    {
        Definition = this.tool.GetDefinition(),
        ChatThread = chat ?? new ChatThread { Folders = [ChatFolders.Read(this.photos)] },
        Provider = new ProviderOfTheChat(),
        ProviderSettings = provider ?? AIStudio.Settings.Provider.NONE,
        OfferedToolDefinitions = offeredTools ?? [],
        SettingsManager = this.settingsManager,
        SettingsValues = settingsValues,
        MinimumProviderConfidence = ConfidenceLevel.MEDIUM,
        ProviderConfidence = ConfidenceLevel.HIGH
    };

    /// <summary>
    /// The provider the call comes from, known by the ID of the one in the settings.
    /// </summary>
    private sealed class ProviderOfTheChat : NoProvider, IProvider
    {
        string IProvider.ConfiguredProviderId => PROVIDER_ID;
    }
}