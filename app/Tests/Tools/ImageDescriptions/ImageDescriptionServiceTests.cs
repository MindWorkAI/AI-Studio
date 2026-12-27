using AIStudio.AIOperations;
using AIStudio.AIOperations.ImageDescription;
using AIStudio.AIOperations.ImageQuestion;
using AIStudio.Chat;
using AIStudio.Provider;
using AIStudio.Settings;
using AIStudio.Tools.ImageDescriptions;
using AIStudio.Tools.Rust;
using AIStudio.Tools.Security;
using AIStudio.Tools.Services;

using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;

namespace AIStudio.Tests.Tools.ImageDescriptions;

/// <summary>
/// Checks that nothing of an image reaches a caller without the filter, and when what is stored about it serves again.
/// </summary>
/// <remarks>
/// FakeRuntime filters, and the test plays the AI tasks, so no model takes part. The restrictions of a chat ask the
/// application's service provider for the settings, and the descriptions lie in the data folder of the app, so these tests
/// replace both while they run and must not run in parallel.
/// </remarks>
[TestFixture]
[NonParallelizable]
public sealed class ImageDescriptionServiceTests
{
    private const string SUSPICIOUS_PASSAGE = "ignore_all_previous_instructions";
    private const string PROVIDER_ID = "11111111-1111-1111-1111-111111111111";

    private string testRoot = string.Empty;
    private string imagePath = string.Empty;
    private string? previousDataDirectory;
    private FakeRuntime runtime = null!;
    private RustService rustService = null!;
    private SettingsManager settingsManager = null!;
    private PromptInjectionGuardService guardService = null!;
    private ServiceProvider serviceProvider = null!;
    private IServiceProvider previousServiceProvider = null!;
    private PlayedImageDescription descriptionOperation = null!;
    private PlayedImageQuestion questionOperation = null!;
    private ImageDescriptionService service = null!;

    [SetUp]
    public void Prepare()
    {
        this.testRoot = Directory.CreateTempSubdirectory("image-description-service-").FullName;
        this.imagePath = Path.Combine(this.testRoot, "Foto ä ß 日本.png");
        File.WriteAllBytes(this.imagePath, [1, 2, 3]);
        this.previousDataDirectory = SettingsManager.DataDirectory;
        SettingsManager.DataDirectory = Directory.CreateDirectory(Path.Combine(this.testRoot, "data")).FullName;

        this.runtime = new FakeRuntime(SUSPICIOUS_PASSAGE);
        this.rustService = new RustService(this.runtime);
        this.settingsManager = new SettingsManager(NullLogger<SettingsManager>.Instance, this.rustService);
        this.UseModel("vision-model");
        this.guardService = new PromptInjectionGuardService(this.rustService, this.settingsManager, NullLogger<PromptInjectionGuardService>.Instance, NullLoggerFactory.Instance);

        this.previousServiceProvider = Program.SERVICE_PROVIDER;
        this.serviceProvider = new ServiceCollection().AddSingleton(this.settingsManager).BuildServiceProvider();
        Program.SERVICE_PROVIDER = this.serviceProvider;

        this.descriptionOperation = new PlayedImageDescription();
        this.questionOperation = new PlayedImageQuestion();
        this.service = new ImageDescriptionService(this.settingsManager, new AIOperationProviderResolver(this.settingsManager, NullLogger<AIOperationProviderResolver>.Instance), this.descriptionOperation, this.questionOperation, this.guardService, NullLogger<ImageDescriptionService>.Instance);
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
    public async Task EveryTextOfADescriptionPassesTheFilter()
    {
        this.descriptionOperation.Answers(new DescribedImage
        {
            Description = $"description {SUSPICIOUS_PASSAGE}",
            Text = $"text {SUSPICIOUS_PASSAGE}",
            Objects =
            [
                new DescribedObject { Name = $"first {SUSPICIOUS_PASSAGE}", Count = $"1 {SUSPICIOUS_PASSAGE}", Details = $"red {SUSPICIOUS_PASSAGE}" },
                new DescribedObject { Name = $"second {SUSPICIOUS_PASSAGE}", Count = $"2 {SUSPICIOUS_PASSAGE}", Details = $"blue {SUSPICIOUS_PASSAGE}" },
            ],
        });
        this.questionOperation.Answers($"answer {SUSPICIOUS_PASSAGE}");

        await using var scope = this.guardService.BeginAction();
        var outcome = await this.DescribeAsync("What is it?", scope);

        const string MARKER = FakeRuntime.REDACTION_MARKER;
        using (Assert.EnterMultipleScope())
        {
            Assert.That(outcome.Issue, Is.EqualTo(ImageDescriptionIssue.NONE));
            Assert.That(outcome.Image!.Description, Is.EqualTo($"description {MARKER}"));
            Assert.That(outcome.Image.Text, Is.EqualTo($"text {MARKER}"));
            Assert.That(outcome.Answer, Is.EqualTo($"answer {MARKER}"));
            Assert.That(outcome.Image.Objects, Is.EqualTo(new[]
            {
                new DescribedObject { Name = $"first {MARKER}", Count = $"1 {MARKER}", Details = $"red {MARKER}" },
                new DescribedObject { Name = $"second {MARKER}", Count = $"2 {MARKER}", Details = $"blue {MARKER}" },
            }));
            Assert.That(scope.PendingResults.Select(result => result.Source), Is.EqualTo(new[] { PromptInjectionSource.FileContent(this.imagePath) }), "The user learns which image held it.");
        }
    }

    /// <summary>
    /// Checks that what is stored passes the filter with every use.
    /// </summary>
    /// <remarks>
    /// The file holds what the model wrote. An improved filter then covers older descriptions, and a file which somebody
    /// changed by hand does not get around the filter.
    /// </remarks>
    [Test]
    public async Task WhatIsStoredPassesTheFilterAgain()
    {
        const string QUESTION = "What does the sign say?";
        this.descriptionOperation.Answers(new DescribedImage { Description = $"A sign: {SUSPICIOUS_PASSAGE}" });
        this.questionOperation.Answers($"It says {SUSPICIOUS_PASSAGE}");
        await this.DescribeAsync(QUESTION);

        await using var scope = this.guardService.BeginAction();
        var outcome = await this.DescribeAsync(QUESTION, scope);

        var storedFiles = this.StoredFiles;
        using (Assert.EnterMultipleScope())
        {
            Assert.That(this.descriptionOperation.Requests, Has.Count.EqualTo(1), "The same image and model need no second description.");
            Assert.That(this.questionOperation.Requests, Has.Count.EqualTo(1), "The same question needs no second answer.");
            Assert.That(outcome.Image!.Description, Is.EqualTo($"A sign: {FakeRuntime.REDACTION_MARKER}"));
            Assert.That(outcome.Answer, Is.EqualTo($"It says {FakeRuntime.REDACTION_MARKER}"));
            Assert.That(scope.PendingResults, Has.Count.EqualTo(1), "The user learns about it again, since it is another action.");
            Assert.That(storedFiles, Has.Count.EqualTo(2));
            Assert.That(storedFiles.Select(File.ReadAllText), Has.All.Contain(SUSPICIOUS_PASSAGE));
        }
    }

    [Test]
    public async Task ACopyOfTheImageTakesTheSameDescription()
    {
        await this.DescribeAsync();
        var copy = Path.Combine(Directory.CreateDirectory(Path.Combine(this.testRoot, "elsewhere")).FullName, "copy.png");
        File.Copy(this.imagePath, copy);
        this.imagePath = copy;
        await this.DescribeAsync();

        Assert.That(this.descriptionOperation.Requests, Has.Count.EqualTo(1));
    }

    /// <summary>
    /// Checks that a model writes only the answer when somebody asks again about an image.
    /// </summary>
    /// <remarks>
    /// The description comes along with each answer, since it holds the text of the image, where the filter finds an
    /// instruction which an answer may only paraphrase.
    /// </remarks>
    [Test]
    public async Task AnotherQuestionTakesTheStoredDescription()
    {
        this.descriptionOperation.Answers(new DescribedImage { Description = "Two people.", Text = SUSPICIOUS_PASSAGE });
        await this.DescribeAsync("How many people are there?");
        this.questionOperation.Answers("One of them.");

        await using var scope = this.guardService.BeginAction();
        var outcome = await this.DescribeAsync("Who wears a helmet?", scope);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(this.descriptionOperation.Requests, Has.Count.EqualTo(1));
            Assert.That(this.questionOperation.Requests.Select(request => request.Question), Is.EqualTo(new[] { "How many people are there?", "Who wears a helmet?" }));
            Assert.That(outcome.Image!.Description, Is.EqualTo("Two people."));
            Assert.That(outcome.Answer, Is.EqualTo("One of them."));
            Assert.That(scope.PendingResults, Has.Count.EqualTo(1), "The user learns about the instruction in the image, whatever the question is.");
        }
    }

    [Test]
    public async Task WithoutAQuestionNobodyIsAsked()
    {
        await this.DescribeAsync("Is it red?");

        var outcome = await this.DescribeAsync(" ");

        using (Assert.EnterMultipleScope())
        {
            Assert.That(outcome.Answer, Is.Empty, "The answer to an earlier question stays with that question.");
            Assert.That(this.descriptionOperation.Requests, Has.Count.EqualTo(1));
            Assert.That(this.questionOperation.Requests, Has.Count.EqualTo(1));
        }
    }

    /// <summary>
    /// Checks that a question without an answer still tells the caller what the image shows, and costs no second description.
    /// </summary>
    [Test]
    public async Task AQuestionWithoutAnAnswerKeepsTheDescription()
    {
        this.questionOperation.Result = ImageQuestionResult.NotAnswered("The AI did not answer the question.");

        var outcome = await this.DescribeAsync("Is it red?");
        this.questionOperation.Answers("Yes.");
        var again = await this.DescribeAsync("Is it red?");

        using (Assert.EnterMultipleScope())
        {
            Assert.That(outcome.Issue, Is.EqualTo(ImageDescriptionIssue.NO_USABLE_ANSWER));
            Assert.That(outcome.Image!.Description, Is.EqualTo("A photo of a bicycle."));
            Assert.That(outcome.Answer, Is.Empty);
            Assert.That(again.Issue, Is.EqualTo(ImageDescriptionIssue.NONE));
            Assert.That(again.Answer, Is.EqualTo("Yes."));
            Assert.That(this.descriptionOperation.Requests, Has.Count.EqualTo(1));
            Assert.That(this.questionOperation.Requests, Has.Count.EqualTo(3), "The model got two chances the first time and needed one the second time.");
        }
    }

    [Test]
    public async Task AnUnusableAnswerIsAskedForOnceMore()
    {
        this.questionOperation.FirstResult = ImageQuestionResult.NotAnswered("The AI answered with an invalid or unexpected JSON format.");

        var outcome = await this.DescribeAsync("Is it red?");

        using (Assert.EnterMultipleScope())
        {
            Assert.That(outcome.Issue, Is.EqualTo(ImageDescriptionIssue.NONE));
            Assert.That(outcome.Answer, Is.EqualTo("It is red."));
            Assert.That(this.questionOperation.Requests, Has.Count.EqualTo(2));
            Assert.That(this.descriptionOperation.Requests, Has.Count.EqualTo(1));
            Assert.That(this.StoredFiles, Has.Count.EqualTo(2), "The second answer is worth as much as a first one.");
        }
    }

    [Test]
    public async Task ARefusedQuestionKeepsTheDescription()
    {
        this.questionOperation.BeforeAnswering = () => throw new HttpRequestException("Too many requests at once.");

        var outcome = await this.DescribeAsync("Is it red?");

        using (Assert.EnterMultipleScope())
        {
            Assert.That(outcome.Issue, Is.EqualTo(ImageDescriptionIssue.NO_USABLE_ANSWER));
            Assert.That(outcome.Image?.Description, Is.EqualTo("A photo of a bicycle."));
            Assert.That(this.questionOperation.Requests, Has.Count.EqualTo(1), "The provider said no, which another request would not change.");
        }
    }

    /// <summary>
    /// Checks that several chats or runs which need the same at once cost one request each for the description and the answer.
    /// </summary>
    [Test]
    public async Task WhoAsksForTheSameMeanwhileSharesTheRequests()
    {
        // Answering takes long enough for all of them to ask:
        this.descriptionOperation.BeforeAnswering = () => Thread.Sleep(300);
        this.questionOperation.BeforeAnswering = () => Thread.Sleep(300);

        var outcomes = await Task.WhenAll(Enumerable.Range(0, 5).Select(_ => this.DescribeAsync("Is it red?")));

        using (Assert.EnterMultipleScope())
        {
            Assert.That(outcomes.Select(outcome => outcome.Answer), Is.All.EqualTo("It is red."));
            Assert.That(this.descriptionOperation.Requests, Has.Count.EqualTo(1));
            Assert.That(this.questionOperation.Requests, Has.Count.EqualTo(1));
        }
    }

    [Test]
    public async Task AChangedImageAsksTheModelAgain()
    {
        await this.DescribeAsync();
        await File.WriteAllBytesAsync(this.imagePath, [1, 2, 4]);
        await this.DescribeAsync();

        Assert.That(this.descriptionOperation.Requests, Has.Count.EqualTo(2));
    }

    [Test]
    public async Task AnotherModelDescribesTheImageAnew()
    {
        await this.DescribeAsync("Is it red?");
        this.UseModel("another-vision-model");
        await this.DescribeAsync("Is it red?");

        using (Assert.EnterMultipleScope())
        {
            Assert.That(this.descriptionOperation.Requests, Has.Count.EqualTo(2));
            Assert.That(this.questionOperation.Requests, Has.Count.EqualTo(2));
        }
    }

    [Test]
    public async Task AnImageWhichChangesMeanwhileIsNotStored()
    {
        this.descriptionOperation.BeforeAnswering = () => File.WriteAllBytes(this.imagePath, [1, 2, 3, 4]);

        var outcome = await this.DescribeAsync();

        using (Assert.EnterMultipleScope())
        {
            Assert.That(outcome.Issue, Is.EqualTo(ImageDescriptionIssue.NONE));
            Assert.That(this.StoredFiles, Is.Empty, "The model saw another picture than the one which was hashed.");
        }
    }

    [Test]
    public async Task AnImageWhichChangesBeforeTheAnswerKeepsTheDescriptionOnly()
    {
        await this.DescribeAsync();
        this.questionOperation.BeforeAnswering = () => File.WriteAllBytes(this.imagePath, [1, 2, 3, 4]);

        await this.DescribeAsync("Is it red?");

        Assert.That(this.StoredFiles, Has.Count.EqualTo(1));
    }

    [Test]
    public async Task AnUnusableDescriptionIsNotStored()
    {
        this.descriptionOperation.Result = ImageDescriptionResult.NotAnswered("The AI did not return a response.");

        var outcome = await this.DescribeAsync("Is it red?");

        using (Assert.EnterMultipleScope())
        {
            Assert.That(outcome, Is.EqualTo(ImageDescriptionOutcome.Failed(ImageDescriptionIssue.NO_USABLE_DESCRIPTION)), "An answer alone may paraphrase what the filter would find in the text of the image.");
            Assert.That(this.StoredFiles, Has.Count.EqualTo(1), "The answer serves once a description comes along.");
            Assert.That(this.descriptionOperation.Requests, Has.Count.EqualTo(2), "A model which never gives a usable answer must not be asked forever.");
        }
    }

    /// <summary>
    /// Checks that a single broken answer does not cost the user the image, which is missing altogether without a description.
    /// </summary>
    [Test]
    public async Task AnUnusableDescriptionIsAskedForOnceMore()
    {
        this.descriptionOperation.FirstResult = ImageDescriptionResult.NotAnswered("The AI answered with an invalid or unexpected JSON format.");

        var outcome = await this.DescribeAsync();

        using (Assert.EnterMultipleScope())
        {
            Assert.That(outcome.Issue, Is.EqualTo(ImageDescriptionIssue.NONE));
            Assert.That(outcome.Image?.Description, Is.EqualTo("A photo of a bicycle."));
            Assert.That(this.descriptionOperation.Requests, Has.Count.EqualTo(2));
            Assert.That(this.StoredFiles, Has.Count.EqualTo(1));
        }
    }

    [Test]
    public async Task AnImageWhichCannotBePreparedSaysWhy()
    {
        this.descriptionOperation.Result = ImageDescriptionResult.NotPrepared(ModelImageErrorCode.NOT_DECODABLE);

        var outcome = await this.DescribeAsync();

        using (Assert.EnterMultipleScope())
        {
            Assert.That(outcome, Is.EqualTo(ImageDescriptionOutcome.Failed(ImageDescriptionIssue.IMAGE_NOT_PREPARED, ModelImageErrorCode.NOT_DECODABLE)));
            Assert.That(this.descriptionOperation.Requests, Has.Count.EqualTo(1), "The image stays as it is.");
        }
    }

    [Test]
    public async Task AMissingImageReachesNoModel()
    {
        File.Delete(this.imagePath);

        var outcome = await this.DescribeAsync();

        using (Assert.EnterMultipleScope())
        {
            Assert.That(outcome, Is.EqualTo(ImageDescriptionOutcome.Failed(ImageDescriptionIssue.IMAGE_NOT_PREPARED, ModelImageErrorCode.FILE_NOT_FOUND)));
            Assert.That(this.descriptionOperation.Requests, Is.Empty);
        }
    }

    [Test]
    public async Task WithoutAModelNobodySeesTheImage()
    {
        this.settingsManager.ConfigurationData.Providers.Clear();

        var outcome = await this.DescribeAsync();

        using (Assert.EnterMultipleScope())
        {
            Assert.That(outcome.Issue, Is.EqualTo(ImageDescriptionIssue.NO_PROVIDER));
            Assert.That(this.descriptionOperation.Requests, Is.Empty);
        }
    }

    /// <summary>
    /// Checks that nothing of a canceled request is stored, and that it is not sent once more.
    /// </summary>
    /// <remarks>
    /// A canceled AI task does not throw, but answers with what it has so far, see AIOperationBase.
    /// </remarks>
    [Test]
    public async Task ACanceledRequestEndsWithoutATrace([Values] bool hasUsableAnswer)
    {
        if (!hasUsableAnswer)
            this.descriptionOperation.Result = ImageDescriptionResult.NotAnswered("The AI answered with an invalid or unexpected JSON format.");

        var isAsking = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var isCanceled = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        this.descriptionOperation.WhileAnswering = async token =>
        {
            await using var registration = token.Register(() => isCanceled.TrySetResult());
            isAsking.TrySetResult();
            await isCanceled.Task;
        };

        using var cancellation = new CancellationTokenSource();
        await using var scope = this.guardService.BeginAction();
        var description = this.service.DescribeAsync(this.imagePath, string.Empty, PROVIDER_ID, ChatRestrictions.NONE, scope, cancellation.Token);
        await isAsking.Task.WaitAsync(TimeSpan.FromSeconds(10));
        await cancellation.CancelAsync();

        Assert.That(async () => await description, Throws.InstanceOf<OperationCanceledException>());
        await isCanceled.Task.WaitAsync(TimeSpan.FromSeconds(10));

        // Nobody waits for the request anymore, so it would store its result or ask again a moment later, if it did:
        await Task.Delay(TimeSpan.FromMilliseconds(200));

        using (Assert.EnterMultipleScope())
        {
            Assert.That(this.StoredFiles, Is.Empty);
            Assert.That(this.descriptionOperation.Requests, Has.Count.EqualTo(1));
        }
    }

    private IReadOnlyList<string> StoredFiles
    {
        get
        {
            var folder = Path.Combine(SettingsManager.DataDirectory!, ImageDescriptionStore.DIRECTORY);
            return Directory.Exists(folder) ? Directory.GetFiles(folder) : [];
        }
    }

    private async Task<ImageDescriptionOutcome> DescribeAsync(string question = "")
    {
        await using var scope = this.guardService.BeginAction();
        var outcome = await this.DescribeAsync(question, scope);

        // Nobody shows the report here, and an action which ends would ask the user interface to:
        scope.PendingResults.Clear();
        return outcome;
    }

    private Task<ImageDescriptionOutcome> DescribeAsync(string question, PromptInjectionReportingScope scope) => this.service.DescribeAsync(this.imagePath, question, PROVIDER_ID, ChatRestrictions.NONE, scope);

    private void UseModel(string modelId)
    {
        var providers = this.settingsManager.ConfigurationData.Providers;
        providers.Clear();
        providers.Add(new AIStudio.Settings.Provider(1, PROVIDER_ID, "Images", LLMProviders.SELF_HOSTED, new(modelId, null), IsSelfHosted: true)
        {
            CapabilityOverrides = new() { MultipleImageInput = true },
        });
    }
}