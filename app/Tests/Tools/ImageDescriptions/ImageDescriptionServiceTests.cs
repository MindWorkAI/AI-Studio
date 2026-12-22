using AIStudio.AIOperations;
using AIStudio.AIOperations.ImageDescription;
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
/// Checks that nothing of an image reaches a caller without the filter, and when a stored description serves again.
/// </summary>
/// <remarks>
/// FakeRuntime filters, and the test plays the AI task, so no model takes part. The restrictions of a chat ask the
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
    private PlayedOperation operation = null!;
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

        this.operation = new PlayedOperation();
        this.service = new ImageDescriptionService(this.settingsManager, new AIOperationProviderResolver(this.settingsManager, NullLogger<AIOperationProviderResolver>.Instance), this.operation, this.guardService, NullLogger<ImageDescriptionService>.Instance);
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
        this.operation.Answers(new DescribedImage
        {
            Description = $"description {SUSPICIOUS_PASSAGE}",
            Text = $"text {SUSPICIOUS_PASSAGE}",
            Answer = $"answer {SUSPICIOUS_PASSAGE}",
            Objects =
            [
                new DescribedObject { Name = $"first {SUSPICIOUS_PASSAGE}", Count = $"1 {SUSPICIOUS_PASSAGE}", Details = $"red {SUSPICIOUS_PASSAGE}" },
                new DescribedObject { Name = $"second {SUSPICIOUS_PASSAGE}", Count = $"2 {SUSPICIOUS_PASSAGE}", Details = $"blue {SUSPICIOUS_PASSAGE}" },
            ],
        });

        await using var scope = this.guardService.BeginAction();
        var outcome = await this.DescribeAsync("What is it?", scope);

        const string MARKER = FakeRuntime.REDACTION_MARKER;
        using (Assert.EnterMultipleScope())
        {
            Assert.That(outcome.Issue, Is.EqualTo(ImageDescriptionIssue.NONE));
            Assert.That(outcome.WasStored, Is.False);
            Assert.That(outcome.Image!.Description, Is.EqualTo($"description {MARKER}"));
            Assert.That(outcome.Image.Text, Is.EqualTo($"text {MARKER}"));
            Assert.That(outcome.Image.Answer, Is.EqualTo($"answer {MARKER}"));
            Assert.That(outcome.Image.Objects, Is.EqualTo(new[]
            {
                new DescribedObject { Name = $"first {MARKER}", Count = $"1 {MARKER}", Details = $"red {MARKER}" },
                new DescribedObject { Name = $"second {MARKER}", Count = $"2 {MARKER}", Details = $"blue {MARKER}" },
            }));
            Assert.That(scope.PendingResults.Select(result => result.Source), Is.EqualTo(new[] { PromptInjectionSource.FileContent(this.imagePath) }), "The user learns which image held it.");
        }
    }

    /// <summary>
    /// Checks that a stored description passes the filter with every use.
    /// </summary>
    /// <remarks>
    /// The file holds what the model wrote. An improved filter then covers older descriptions, and a file which somebody
    /// changed by hand does not get around the filter.
    /// </remarks>
    [Test]
    public async Task AStoredDescriptionPassesTheFilterAgain()
    {
        this.operation.Answers(new DescribedImage { Description = $"A sign: {SUSPICIOUS_PASSAGE}" });
        await this.DescribeAsync();

        await using var scope = this.guardService.BeginAction();
        var outcome = await this.DescribeAsync(string.Empty, scope);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(this.operation.Requests, Has.Count.EqualTo(1), "The same image, question, and model need no second request.");
            Assert.That(outcome.WasStored, Is.True);
            Assert.That(outcome.Image!.Description, Is.EqualTo($"A sign: {FakeRuntime.REDACTION_MARKER}"));
            Assert.That(scope.PendingResults, Has.Count.EqualTo(1), "The user learns about it again, since it is another action.");
            Assert.That(await File.ReadAllTextAsync(this.StoredFiles.Single()), Does.Contain(SUSPICIOUS_PASSAGE));
        }
    }

    [Test]
    public async Task ACopyOfTheImageTakesTheSameDescription()
    {
        await this.DescribeAsync();
        var copy = Path.Combine(Directory.CreateDirectory(Path.Combine(this.testRoot, "elsewhere")).FullName, "copy.png");
        File.Copy(this.imagePath, copy);
        this.imagePath = copy;

        Assert.That((await this.DescribeAsync()).WasStored, Is.True);
    }

    [Test]
    public async Task AnotherQuestionAsksTheModelAgain()
    {
        await this.DescribeAsync();
        await this.DescribeAsync("How many people are there?");

        Assert.That(this.operation.Requests.Select(request => request.Question), Is.EqualTo(new[] { string.Empty, "How many people are there?" }));
    }

    [Test]
    public async Task AChangedImageAsksTheModelAgain()
    {
        await this.DescribeAsync();
        await File.WriteAllBytesAsync(this.imagePath, [1, 2, 4]);
        var outcome = await this.DescribeAsync();

        using (Assert.EnterMultipleScope())
        {
            Assert.That(outcome.WasStored, Is.False);
            Assert.That(this.operation.Requests, Has.Count.EqualTo(2));
        }
    }

    [Test]
    public async Task AnotherModelDescribesTheImageAnew()
    {
        await this.DescribeAsync();
        this.UseModel("another-vision-model");
        await this.DescribeAsync();

        Assert.That(this.operation.Requests, Has.Count.EqualTo(2));
    }

    [Test]
    public async Task AnImageWhichChangesMeanwhileIsNotStored()
    {
        this.operation.BeforeAnswering = () => File.WriteAllBytes(this.imagePath, [1, 2, 3, 4]);

        var outcome = await this.DescribeAsync();

        using (Assert.EnterMultipleScope())
        {
            Assert.That(outcome.Issue, Is.EqualTo(ImageDescriptionIssue.NONE));
            Assert.That(this.StoredFiles, Is.Empty, "The model saw another picture than the one which was hashed.");
        }
    }

    [Test]
    public async Task AnUnusableAnswerIsNotStored()
    {
        this.operation.Result = ImageDescriptionResult.NotAnswered("The AI did not return a response.");

        var outcome = await this.DescribeAsync();

        using (Assert.EnterMultipleScope())
        {
            Assert.That(outcome.Issue, Is.EqualTo(ImageDescriptionIssue.NO_USABLE_ANSWER));
            Assert.That(outcome.Image, Is.Null);
            Assert.That(this.StoredFiles, Is.Empty);
        }
    }

    [Test]
    public async Task AnImageWhichCannotBePreparedSaysWhy()
    {
        this.operation.Result = ImageDescriptionResult.NotPrepared(ModelImageErrorCode.NOT_DECODABLE);

        Assert.That(await this.DescribeAsync(), Is.EqualTo(ImageDescriptionOutcome.Failed(ImageDescriptionIssue.IMAGE_NOT_PREPARED, ModelImageErrorCode.NOT_DECODABLE)));
    }

    [Test]
    public async Task AMissingImageReachesNoModel()
    {
        File.Delete(this.imagePath);

        var outcome = await this.DescribeAsync();

        using (Assert.EnterMultipleScope())
        {
            Assert.That(outcome, Is.EqualTo(ImageDescriptionOutcome.Failed(ImageDescriptionIssue.IMAGE_NOT_PREPARED, ModelImageErrorCode.FILE_NOT_FOUND)));
            Assert.That(this.operation.Requests, Is.Empty);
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
            Assert.That(this.operation.Requests, Is.Empty);
        }
    }

    [Test]
    public async Task ACanceledRequestStoresNothing()
    {
        using var cancellation = new CancellationTokenSource();
        this.operation.BeforeAnswering = cancellation.Cancel;
        await using var scope = this.guardService.BeginAction();
        var description = this.service.DescribeAsync(this.imagePath, string.Empty, PROVIDER_ID, ChatRestrictions.NONE, scope, cancellation.Token);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(async () => await description, Throws.InstanceOf<OperationCanceledException>());
            Assert.That(this.StoredFiles, Is.Empty);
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

    /// <summary>
    /// Plays the AI task: it answers with what the test says, and notes what it was asked.
    /// </summary>
    private sealed class PlayedOperation : IAIOperation<ImageDescriptionRequest, ImageDescriptionResult>
    {
        public List<ImageDescriptionRequest> Requests { get; } = [];

        public ImageDescriptionResult Result { get; set; } = new(true, string.Empty, ModelImageErrorCode.NONE, new DescribedImage { Description = "A photo of a bicycle." });

        public Action? BeforeAnswering { get; set; }

        public string Id => "Played";

        public AIStudio.Tools.Components Component => AIStudio.Tools.Components.NONE;

        public void Answers(DescribedImage image) => this.Result = new(true, string.Empty, ModelImageErrorCode.NONE, image);

        public ConfidenceLevel GetRequiredConfidence(ImageDescriptionRequest request) => request.Restrictions.ProviderConfidence;

        public Task<ImageDescriptionResult> RunAsync(ImageDescriptionRequest request, AIOperationContext context, CancellationToken token = default)
        {
            this.Requests.Add(request);
            this.BeforeAnswering?.Invoke();
            return Task.FromResult(this.Result);
        }
    }
}