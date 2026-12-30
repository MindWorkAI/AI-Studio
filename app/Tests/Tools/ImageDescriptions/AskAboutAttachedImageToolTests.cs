using System.Text.Json;

using AIStudio.AIOperations;
using AIStudio.AIOperations.ImageQuestion;
using AIStudio.Chat;
using AIStudio.Provider;
using AIStudio.Settings;
using AIStudio.Settings.DataModel;
using AIStudio.Tools;
using AIStudio.Tools.Databases;
using AIStudio.Tools.ImageDescriptions;
using AIStudio.Tools.Rust;
using AIStudio.Tools.Security;
using AIStudio.Tools.Services;
using AIStudio.Tools.ToolCallingSystem;
using AIStudio.Tools.ToolCallingSystem.ToolCallingImplementations;
using AIStudio.Tools.ToolCallingSystem.ToolCallingImplementations.FileParts;

using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;

namespace AIStudio.Tests.Tools.ImageDescriptions;

/// <summary>
/// Checks when the model of a chat may ask about the attached images, which image it asks about, and what it gets.
/// </summary>
/// <remarks>
/// The images are files of a few bytes: the test plays the AI tasks which look at them, and FakeRuntime filters and counts
/// four characters as a token. The descriptions lie in the data folder of the app, and the restrictions of a chat ask the
/// application's service provider for the settings, so these tests must not run in parallel.
/// </remarks>
[TestFixture]
[NonParallelizable]
public sealed class AskAboutAttachedImageToolTests
{
    private const string SUSPICIOUS_PASSAGE = "ignore_all_previous_instructions";
    private const string FIRST_IMAGE = """{"image":1,"question":"Welche Farbe hat es?"}""";

    private string testRoot = string.Empty;
    private string? previousDataDirectory;
    private FakeRuntime runtime = null!;
    private RustService rustService = null!;
    private SettingsManager settingsManager = null!;
    private ServiceProvider serviceProvider = null!;
    private IServiceProvider previousServiceProvider = null!;
    private PlayedImageDescription descriptionOperation = null!;
    private PlayedImageQuestion questionOperation = null!;
    private ContextWindowRoom contextWindowRoom = null!;
    private AttachedImageService attachedImageService = null!;
    private AskAboutAttachedImageTool tool = null!;

    /// <summary>
    /// The provider of the chat, on the own computer. Every scheme of the app trusts it most.
    /// </summary>
    private AIStudio.Settings.Provider chatProvider = null!;

    [SetUp]
    public void Prepare()
    {
        this.testRoot = Directory.CreateTempSubdirectory("ask-about-attached-image-").FullName;
        this.previousDataDirectory = SettingsManager.DataDirectory;
        SettingsManager.DataDirectory = Directory.CreateDirectory(Path.Combine(this.testRoot, "data")).FullName;

        this.runtime = new FakeRuntime(SUSPICIOUS_PASSAGE);
        this.rustService = new RustService(this.runtime);
        this.settingsManager = new SettingsManager(NullLogger<SettingsManager>.Instance, this.rustService);
        this.chatProvider = this.AddProvider(1, LLMProviders.SELF_HOSTED, readsImages: true);
        var guardService = new PromptInjectionGuardService(this.rustService, this.settingsManager, NullLogger<PromptInjectionGuardService>.Instance, NullLoggerFactory.Instance);

        this.previousServiceProvider = Program.SERVICE_PROVIDER;
        this.serviceProvider = new ServiceCollection().AddSingleton(this.settingsManager).AddSingleton(guardService).BuildServiceProvider();
        Program.SERVICE_PROVIDER = this.serviceProvider;

        this.descriptionOperation = new PlayedImageDescription();
        this.questionOperation = new PlayedImageQuestion();
        var databaseClientProvider = new DatabaseClientProvider(this.rustService, NullLoggerFactory.Instance);
        var descriptionService = new ImageDescriptionService(this.settingsManager, new AIOperationProviderResolver(this.settingsManager, NullLogger<AIOperationProviderResolver>.Instance), this.descriptionOperation, this.questionOperation, guardService, NullLogger<ImageDescriptionService>.Instance);
        this.attachedImageService = new AttachedImageService(this.settingsManager, descriptionService, databaseClientProvider, guardService, MessageBus.INSTANCE, NullLogger<AttachedImageService>.Instance);
        this.contextWindowRoom = new ContextWindowRoom(new ConversationTokenCounter(this.rustService, databaseClientProvider, NullLogger<ConversationTokenCounter>.Instance), NullLogger<ContextWindowRoom>.Instance);
        this.tool = new AskAboutAttachedImageTool(this.attachedImageService, this.contextWindowRoom, guardService, NullLogger<AskAboutAttachedImageTool>.Instance);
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
    public async Task TheModelGetsTheAnswerAboutTheImageItNames()
    {
        var chat = Chat(this.Message("Look at this.", "Fahrrad.png"), this.Message("And at these.", "Baum.png", "Straße ä ß 日本.png"));

        var result = await this.AskAsync("""{"image":3,"question":" Welche Farbe hat es? "}""", chat);

        var request = this.questionOperation.Requests.Single();
        using (Assert.EnterMultipleScope())
        {
            Assert.That(result.JsonContent!.ToJsonString(), Is.EqualTo("""{"image":3,"answer":"It is red."}"""), "The description stands in the message already.");
            Assert.That(Path.GetFileName(request.Image.FilePath).Normalize(), Is.EqualTo("Straße ä ß 日本.png"), "The numbers count on through the whole chat.");
            Assert.That(request.Question, Is.EqualTo("Welche Farbe hat es?"));
            Assert.That(result.WebAddressesCountAsGiven, Is.False, "The model which answers read the question, which an image could make it put into an address.");
        }
    }

    /// <summary>
    /// Checks that the tool means the same image by a number as the messages do.
    /// </summary>
    /// <remarks>
    /// A message without a text never reaches the model, so its images get no number either.
    /// </remarks>
    [Test]
    public async Task TheNumbersAreThoseWhichTheMessagesState()
    {
        var chat = Chat(this.Message("One.", "a.png"), this.Message(string.Empty, "nie gesendet.png"), Answer("A bicycle."), this.Message("Two more.", "b.png", "c.png"));

        await this.attachedImageService.PrepareAsync(chat, this.chatProvider);

        var stated = new List<string>();
        foreach (var block in chat.Blocks)
        {
            var lines = (await ((ContentText)block.Content!).PrepareTextContentForAI(null)).Split('\n').Select(line => line.TrimEnd('\r')).ToList();
            stated.AddRange(lines.Where(line => line.StartsWith("Image ", StringComparison.Ordinal)).Zip(block.Content!.FileAttachments, (number, attachment) => $"{number}: {attachment.FileName}"));
        }

        using (Assert.EnterMultipleScope())
        {
            Assert.That(stated, Is.EqualTo(new[] { "Image 1: a.png", "Image 2: b.png", "Image 3: c.png" }));
            Assert.That(AttachedImageService.ImagesOf(chat).Select(image => $"Image {image.Number}: {image.Attachment.FileName}"), Is.EqualTo(stated));
        }
    }

    [Test]
    public async Task AnInstructionInTheImageNeverReachesTheModel()
    {
        this.questionOperation.Answers($"It says {SUSPICIOUS_PASSAGE}");

        var result = await this.AskAsync(FIRST_IMAGE, this.ChatWithOneImage());

        Assert.That(result.JsonContent!["answer"]!.GetValue<string>(), Is.EqualTo($"It says {FakeRuntime.REDACTION_MARKER}"));
    }

    [Test]
    public async Task OnlyTheAnswerIsWrittenOnceTheImageWasDescribed()
    {
        var chat = this.ChatWithOneImage();
        await this.attachedImageService.PrepareAsync(chat, this.chatProvider);

        await this.AskAsync(FIRST_IMAGE, chat);
        await this.AskAsync(FIRST_IMAGE, chat);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(this.descriptionOperation.Requests, Has.Count.EqualTo(1));
            Assert.That(this.questionOperation.Requests, Has.Count.EqualTo(1), "The same question takes the kept answer.");
        }
    }

    [TestCase(ImageInputMode.DESCRIBE, true, true)]
    [TestCase(ImageInputMode.DESCRIBE, false, false)]
    [TestCase(ImageInputMode.NATIVE, true, false)]
    [TestCase(ImageInputMode.DISABLED, true, false)]
    public async Task TheToolOffersItselfWhereAModelMayLookAtAnImage(ImageInputMode mode, bool readsImages, bool isOffered)
    {
        this.settingsManager.ConfigurationData.App.ImageInputMode = mode;
        this.settingsManager.ConfigurationData.Providers.Clear();
        this.chatProvider = this.AddProvider(1, LLMProviders.SELF_HOSTED, readsImages);

        var function = await this.OfferAsync(this.ChatWithOneImage());

        using (Assert.EnterMultipleScope())
        {
            Assert.That(function is not null, Is.EqualTo(isOffered));
            Assert.That(this.tool.GetDefinition().Activation, Is.EqualTo(ToolActivation.CONTEXT), "Nobody has to select it.");
        }
    }

    [Test]
    public async Task TheToolNeedsAnImageWhoseFileIsThere()
    {
        var chat = this.ChatWithOneImage();
        var withFile = await this.OfferAsync(chat);
        File.Delete(AttachedImageService.ImagesOf(chat).Single().Attachment.FilePath);
        var withoutFile = await this.OfferAsync(chat);
        var withoutImage = await this.OfferAsync(Chat(this.Message("Hello.")));

        using (Assert.EnterMultipleScope())
        {
            Assert.That(withFile, Is.Not.Null);
            Assert.That(withoutFile, Is.Null);
            Assert.That(withoutImage, Is.Null);
        }
    }

    [Test]
    public async Task AnotherImageLeavesTheFunctionAsItWas()
    {
        var one = await this.OfferAsync(this.ChatWithOneImage());
        var two = await this.OfferAsync(Chat(this.Message("Look.", "Baum.png", "Haus.png")));

        Assert.That(two!.DescriptionForLLM, Is.EqualTo(one!.DescriptionForLLM), "The tools stand at the beginning of a request, which the providers cache.");
    }

    [Test]
    public void AnImageOfTheMessageBeingWrittenCountsAsWell()
    {
        var draft = this.Message("Look.", "Entwurf.png").Content!.FileAttachments;

        using (Assert.EnterMultipleScope())
        {
            Assert.That(this.attachedImageService.AnswersQuestions(this.chatProvider, Chat(), AIStudio.Tools.Components.CHAT, draft), Is.True);
            Assert.That(this.attachedImageService.AnswersQuestions(this.chatProvider, Chat(), AIStudio.Tools.Components.CHAT), Is.False);
        }
    }

    [TestCase(1, """{"image":2,"question":"Why?"}""", "Argument 'image' must be the number of an attached image, but was 2. This chat has only image 1.")]
    [TestCase(3, """{"image":4,"question":"Why?"}""", "Argument 'image' must be the number of an attached image, but was 4. This chat has the images 1 to 3.")]
    [TestCase(0, """{"image":1,"question":"Why?"}""", "No image is attached to this chat.")]
    [TestCase(1, """{"image":0,"question":"Why?"}""", "Argument 'image' must be a positive integer, but was 0.")]
    [TestCase(1, """{"image":"1","question":"Why?"}""", "Argument 'image' must be a positive integer, but was \"1\".")]
    [TestCase(1, """{"question":"Why?"}""", "Missing required argument 'image'.")]
    [TestCase(1, """{"image":1}""", "Missing required argument 'question'.")]
    [TestCase(1, """{"image":1,"question":" "}""", "Argument 'question' must be a non-empty string, but was \" \".")]
    public async Task AWrongArgumentIsRefusedWithWhatWouldDo(int imageCount, string json, string expectedMessage)
    {
        var chat = Chat(this.Message("Look.", [..Enumerable.Range(1, imageCount).Select(number => $"{number}.png")]));

        var exception = await Assert.ThrowsAsync<ArgumentException>(() => this.AskAsync(json, chat));

        using (Assert.EnterMultipleScope())
        {
            Assert.That(exception!.Message, Is.EqualTo(expectedMessage));
            Assert.That(this.questionOperation.Requests, Is.Empty);
        }
    }

    [Test]
    public async Task TheModelLearnsWhyThereIsNoAnswer()
    {
        this.questionOperation.Result = ImageQuestionResult.NotAnswered("The AI did not answer the question.");
        var notAnswered = await Assert.ThrowsAsync<FileUnreadableException>(() => this.AskAsync(FIRST_IMAGE, this.ChatWithOneImage()));

        var chat = this.ChatWithOneImage();
        File.Delete(AttachedImageService.ImagesOf(chat).Single().Attachment.FilePath);
        var gone = await Assert.ThrowsAsync<FileUnreadableException>(() => this.AskAsync(FIRST_IMAGE, chat));

        this.descriptionOperation.Result = new(false, string.Empty, ModelImageErrorCode.TOO_MANY_PIXELS, null);
        var tooLarge = await Assert.ThrowsAsync<FileUnreadableException>(() => this.AskAsync(FIRST_IMAGE, Chat(this.Message("Look.", "Plakat.png"))));

        using (Assert.EnterMultipleScope())
        {
            Assert.That(notAnswered!.Message, Is.EqualTo("The AI model which looked at the image gave no usable answer."));
            Assert.That(gone!.Message, Is.EqualTo("The image was gone by the time it was to be read."));
            Assert.That(tooLarge!.Message, Is.EqualTo("The image is too large to be read."));
        }
    }

    [TestCase(ImageInputMode.NATIVE)]
    [TestCase(ImageInputMode.DISABLED)]
    public async Task ACallStopsWhenSomebodyChangedTheSettingMeanwhile(ImageInputMode mode)
    {
        this.settingsManager.ConfigurationData.App.ImageInputMode = mode;

        var chat = this.ChatWithOneImage();
        var exception = await Assert.ThrowsAsync<ToolExecutionBlockedException>(() => this.AskAsync(FIRST_IMAGE, chat));
        var beforehand = await Assert.ThrowsAsync<ToolExecutionBlockedException>(() => this.DescribeCallAsync(FIRST_IMAGE, chat));

        using (Assert.EnterMultipleScope())
        {
            Assert.That(exception!.Message, Is.EqualTo("The app settings no longer let an AI model describe the attached images, so AI Studio did not ask about the image."));
            Assert.That(beforehand!.Message, Is.EqualTo(exception.Message));
            Assert.That(this.questionOperation.Requests, Is.Empty);
        }
    }

    /// <summary>
    /// Checks that a less trusted provider than the one of the chat never sees the image, also when the AI task names its model.
    /// </summary>
    [Test]
    public async Task ALessTrustedProviderNeverSeesTheImage()
    {
        this.settingsManager.ConfigurationData.Providers.Clear();
        this.chatProvider = this.AddProvider(1, LLMProviders.SELF_HOSTED, readsImages: false);
        this.settingsManager.ConfigurationData.ImageDescription.PreselectedProvider = this.AddProvider(2, LLMProviders.MISTRAL, readsImages: true).Id;
        var chat = this.ChatWithOneImage();

        var function = await this.OfferAsync(chat);
        var beforehand = await Assert.ThrowsAsync<ToolExecutionBlockedException>(() => this.DescribeCallAsync(FIRST_IMAGE, chat));
        var exception = await Assert.ThrowsAsync<ToolExecutionBlockedException>(() => this.AskAsync(FIRST_IMAGE, chat));

        using (Assert.EnterMultipleScope())
        {
            Assert.That(function, Is.Null);
            Assert.That(exception!.Message, Is.EqualTo("None of the configured AI models may look at this image right now, so AI Studio did not ask about it."));
            Assert.That(beforehand!.Message, Is.EqualTo(exception.Message), "Nobody is asked about an image which no model may see.");
            Assert.That(this.questionOperation.Requests, Is.Empty);
        }
    }

    [Test]
    public async Task TheUserConfirmsTheImageTheModelAndTheQuestion()
    {
        var chat = this.ChatWithOneImage();

        var description = await this.DescribeCallAsync(FIRST_IMAGE, chat);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(description.Sentences.Select(sentence => sentence.Template), Is.EqualTo(new[] { "The AI wants to know more about the attached image '{0}'.", "AI Studio sends the image to the model '{0}' of the provider '{1}', which answers the question.", "The question is: '{0}'" }));
            Assert.That(description.Sentences[0].Values[0].Items, Is.EqualTo(new[] { AttachedImageService.ImagesOf(chat).Single().Attachment.FilePath }));
            Assert.That(description.Sentences[1].Values.SelectMany(value => value.Items), Is.EqualTo(new[] { "model-1", "Instance 1" }));
            Assert.That(description.Sentences[2].Values[0].Items, Is.EqualTo(new[] { "Welche Farbe hat es?" }));
        }
    }

    /// <summary>
    /// Checks that a blind comparison stays blind: without another model, the one of the chat looks at the image itself.
    /// </summary>
    [Test]
    public async Task NothingNamesTheModelWhereNobodyMayKnowTheOneOfTheChat()
    {
        var chat = this.ChatWithOneImage();
        this.questionOperation.BeforeAnswering = () => throw new ProviderRequestException(ProviderRequestFailureReason.NONE, "The provider 'Instance 1' did not answer.");

        var description = await this.DescribeCallAsync(FIRST_IMAGE, chat, hidesIdentity: true);
        var exception = await Assert.ThrowsAsync<FileUnreadableException>(() => this.AskAsync(FIRST_IMAGE, this.Context(chat, hidesIdentity: true)));

        using (Assert.EnterMultipleScope())
        {
            Assert.That(description.Sentences[1].Template, Is.EqualTo("AI Studio sends the image to an AI model, which answers the question."));
            Assert.That(description.Sentences[1].Values, Is.Empty);
            Assert.That(exception!.Message, Is.EqualTo("The AI model which looked at the image gave no usable answer."), "The user reads the message in the trace of the call.");
        }
    }

    [Test]
    public async Task TheModelLearnsThatTheFileChangedSinceItsDescription()
    {
        var chat = this.ChatWithOneImage();
        var attachments = chat.Blocks[0].Content!.FileAttachments;
        attachments[0] = attachments[0] with { ProvenanceId = Guid.NewGuid(), Version = new FileVersion(new DateTime(2026, 1, 2, 3, 4, 5, DateTimeKind.Utc), 1) };

        var result = await this.AskAsync(FIRST_IMAGE, chat);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(result.JsonContent!["answer"]!.GetValue<string>(), Is.EqualTo("It is red."));
            Assert.That(result.JsonContent["issues"]!.AsArray().Select(issue => issue!.GetValue<string>()), Is.EqualTo(new[] { "The file of the image changed since it was described for this chat, so this answer may not match the description." }));
        }
    }

    [Test]
    public async Task TheRoomOfTheContextWindowBoundsTheAnswer()
    {
        this.questionOperation.Answers(string.Join('\n', Enumerable.Repeat("Sehr geehrte Damen und Herren \"ä ß 日本\"", 400)));
        var context = this.Context(this.ChatWithOneImage(), contextWindowTokens: 4_000);
        var room = (await this.contextWindowRoom.MeasureAsync(context, CancellationToken.None)).Tokens!.Value;

        var result = await this.AskAsync(FIRST_IMAGE, context);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(FakeRuntime.CountTokens(result.ToModelContent()), Is.LessThanOrEqualTo(room), "The whole result fits, with its names and issues.");
            Assert.That(result.JsonContent!["answer"]!.GetValue<string>(), Is.Not.Empty);
            Assert.That(result.JsonContent["issues"]!.AsArray(), Has.Count.EqualTo(1));
        }
    }

    [Test]
    public async Task WithoutRoomNoModelSeesTheImage()
    {
        var chat = Chat(this.Message(new string('q', 8_000), "Fahrrad.png"));

        var exception = await Assert.ThrowsAsync<ToolExecutionBlockedException>(() => this.AskAsync(FIRST_IMAGE, this.Context(chat, contextWindowTokens: 1_000)));

        using (Assert.EnterMultipleScope())
        {
            Assert.That(exception!.Message, Is.EqualTo("The context window of the current AI model is nearly full, so AI Studio did not ask about the image. A new chat has room for it."));
            Assert.That(this.questionOperation.Requests, Is.Empty);
        }
    }

    private static ChatThread Chat(params ContentBlock[] blocks) => new()
    {
        ChatId = Guid.NewGuid(),
        RuntimeComponent = AIStudio.Tools.Components.CHAT,
        Blocks = [..blocks]
    };

    private static ContentBlock Answer(string text) => new() { Role = ChatRole.AI, ContentType = ContentType.TEXT, Content = new ContentText { Text = text } };

    private ChatThread ChatWithOneImage() => Chat(this.Message("Look at this.", "Fahrrad.png"));

    /// <summary>
    /// A message of the user with images, each with a content of its own, so that no description serves two of them.
    /// </summary>
    private ContentBlock Message(string text, params string[] fileNames)
    {
        var attachments = new List<FileAttachment>();
        foreach (var fileName in fileNames)
        {
            var path = Path.Combine(this.testRoot, fileName);
            File.WriteAllText(path, fileName);
            attachments.Add(FileAttachment.FromPath(path));
        }

        return new() { Role = ChatRole.USER, ContentType = ContentType.TEXT, Content = new ContentText { Text = text, FileAttachments = attachments } };
    }

    private AIStudio.Settings.Provider AddProvider(uint number, LLMProviders llmProvider, bool readsImages)
    {
        var provider = new AIStudio.Settings.Provider(number, Guid.NewGuid().ToString(), $"Instance {number}", llmProvider, new($"model-{number}", null), IsSelfHosted: llmProvider is LLMProviders.SELF_HOSTED)
        {
            CapabilityOverrides = new() { MultipleImageInput = readsImages }
        };

        this.settingsManager.ConfigurationData.Providers.Add(provider);
        return provider;
    }

    private async Task<ToolFunctionDefinition?> OfferAsync(ChatThread chat) => await this.tool.ResolveFunctionAsync(this.tool.GetDefinition(), new ToolResolutionContext
    {
        Provider = this.chatProvider,
        Component = AIStudio.Tools.Components.CHAT,
        ProviderConfidence = ConfidenceLevel.HIGH,
        ChatThread = chat
    });

    private async Task<ToolCallDescription> DescribeCallAsync(string json, ChatThread chat, bool hidesIdentity = false)
    {
        using var arguments = JsonDocument.Parse(json);
        return (await this.tool.DescribeCallAsync(arguments.RootElement, new ToolCallDescriptionContext
        {
            SettingsManager = this.settingsManager,
            ChatThread = chat,
            Provider = new ProviderOfTheChat(this.chatProvider.Id) { HidesIdentity = hidesIdentity },
            ProviderConfidence = ConfidenceLevel.HIGH,
            SettingsValues = new Dictionary<string, string>()
        }))!;
    }

    private Task<ToolExecutionResult> AskAsync(string json, ChatThread chat) => this.AskAsync(json, this.Context(chat));

    private async Task<ToolExecutionResult> AskAsync(string json, ToolExecutionContext context)
    {
        using var arguments = JsonDocument.Parse(json);
        return await this.tool.ExecuteAsync(arguments.RootElement, context);
    }

    private ToolExecutionContext Context(ChatThread chat, int? contextWindowTokens = null, bool hidesIdentity = false) => new()
    {
        Definition = this.tool.GetDefinition(),
        ChatThread = chat,
        Provider = new ProviderOfTheChat(this.chatProvider.Id) { HidesIdentity = hidesIdentity },
        ProviderSettings = contextWindowTokens is { } tokens ? this.chatProvider with { CapabilityOverrides = new() { MultipleImageInput = true, ContextWindowTokens = tokens } } : AIStudio.Settings.Provider.NONE,
        OfferedToolDefinitions = [],
        SettingsManager = this.settingsManager,
        SettingsValues = new Dictionary<string, string>(),
        ProviderConfidence = ConfidenceLevel.HIGH
    };

    /// <summary>
    /// The provider the call comes from, known by the ID of the one in the settings.
    /// </summary>
    private sealed class ProviderOfTheChat(string providerId) : NoProvider, IProvider
    {
        string IProvider.ConfiguredProviderId => providerId;
    }
}