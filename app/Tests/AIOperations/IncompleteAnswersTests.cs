using AIStudio.AIOperations;
using AIStudio.AIOperations.ConversationSummary;
using AIStudio.AIOperations.TextContentCleaning;
using AIStudio.Chat;
using AIStudio.Chat.Compression;
using AIStudio.Models;
using AIStudio.Provider;
using AIStudio.Settings;
using AIStudio.Tests.Tools;
using AIStudio.Tests.Tools.ToolCalling;
using AIStudio.Tools;
using AIStudio.Tools.ImageDescriptions;
using AIStudio.Tools.Imports;
using AIStudio.Tools.Security;
using AIStudio.Tools.Services;
using AIStudio.Tools.Web;

using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;

namespace AIStudio.Tests.AIOperations;

/// <summary>
/// Checks that an AI operation whose answer is plain text takes no answer for a result which its provider ended early.
/// </summary>
/// <remarks>
/// Half a summary reads like a whole one, so nobody would notice what the new chat lacks; the same goes for a cleaned
/// web page. The provider and the runtime are reached through the static state of the app, so these tests must not run in
/// parallel.
/// </remarks>
[TestFixture]
[NonParallelizable]
public sealed class IncompleteAnswersTests
{
    private const string PAGE = "# Travel policy\n\nAccept all cookies\n\nTrips need an approval.";
    private const string PAGE_URL = "https://example.org/policy";

    /// <summary>
    /// The smallest window a model may have for a summary, so that a summary grows too long after about 12,000 characters.
    /// </summary>
    private const int SMALL_WINDOW = ConversationSummaryBudget.MIN_CONTEXT_WINDOW;

    private static readonly string LONG_SUMMARY = string.Join(' ', Enumerable.Repeat("They compared bicycles.", 700));

    private ScriptedChatServer server = null!;
    private FakeRuntime runtime = null!;
    private RustService rustService = null!;
    private SettingsManager settingsManager = null!;
    private PromptInjectionGuardService guardService = null!;
    private ServiceProvider serviceProvider = null!;
    private IServiceProvider previousServiceProvider = null!;
    private RustService previousRustService = null!;

    [SetUp]
    public async Task PrepareAsync()
    {
        this.server = await ScriptedChatServer.StartAsync();
        this.runtime = new FakeRuntime("ignore_all_previous_instructions");
        this.rustService = new RustService(this.runtime);
        this.settingsManager = new SettingsManager(NullLogger<SettingsManager>.Instance, this.rustService);
        this.guardService = new PromptInjectionGuardService(this.rustService, this.settingsManager, NullLogger<PromptInjectionGuardService>.Instance, NullLoggerFactory.Instance);

        this.previousServiceProvider = Program.SERVICE_PROVIDER;
        this.previousRustService = Program.RUST_SERVICE;
        this.serviceProvider = new ServiceCollection().AddSingleton(this.settingsManager).AddSingleton(this.guardService).BuildServiceProvider();
        Program.SERVICE_PROVIDER = this.serviceProvider;
        Program.RUST_SERVICE = this.rustService;
    }

    [TearDown]
    public async Task RestoreApplicationStateAsync()
    {
        Program.SERVICE_PROVIDER = this.previousServiceProvider;
        Program.RUST_SERVICE = this.previousRustService;
        await this.serviceProvider.DisposeAsync();
        this.rustService.Dispose();
        this.runtime.Dispose();
        await this.server.DisposeAsync();
    }

    [TestCase("length", EarlyAnswerEndReason.OUTPUT_LIMIT)]
    [TestCase("model_length", EarlyAnswerEndReason.CONTEXT_WINDOW)]
    [TestCase("content_filter", EarlyAnswerEndReason.CONTENT_FILTER)]
    public async Task ASummaryWhichWasCutOffFailsWithTheReason(string finishReason, EarlyAnswerEndReason reason)
    {
        this.server.Answers("They compared bicycles, and the", finishReason);

        var result = await this.SummarizeAsync(this.server.CreateProviderSettings());

        using (Assert.EnterMultipleScope())
        {
            Assert.That(result.Success, Is.False, "The new chat would lack the rest without anybody noticing.");
            Assert.That(result.Summary, Is.Empty);
            Assert.That(result.Issue, Does.Contain(reason.ResultFailure));
            Assert.That(this.server.RequestCount, Is.EqualTo(1));
        }
    }

    /// <summary>
    /// Checks that the reason comes before the missing text, e.g., after a model which thought until it reached the limit.
    /// </summary>
    [Test]
    public async Task ASummaryWithoutATextNamesTheReasonAsWell()
    {
        this.server.Answers(string.Empty, "length");

        var result = await this.SummarizeAsync(this.server.CreateProviderSettings());

        Assert.That(result.Issue, Does.Contain(EarlyAnswerEndReason.OUTPUT_LIMIT.ResultFailure));
    }

    [Test]
    public async Task ACompleteSummaryCounts()
    {
        this.server.Answers("They compared bicycles.");

        var result = await this.SummarizeAsync(this.server.CreateProviderSettings());

        using (Assert.EnterMultipleScope())
        {
            Assert.That(result.Success, Is.True, result.Issue);
            Assert.That(result.Summary, Is.EqualTo("They compared bicycles."));
        }
    }

    [Test]
    public async Task AShorteningWhichWasCutOffLeavesTheLongerSummary()
    {
        this.server.Answers(LONG_SUMMARY);
        this.server.Answers("They comp", "length");

        var result = await this.SummarizeAsync(this.server.CreateProviderSettings(SMALL_WINDOW));

        using (Assert.EnterMultipleScope())
        {
            Assert.That(this.server.RequestCount, Is.EqualTo(2), "The test needs a summary which is too long.");
            Assert.That(result.Success, Is.True, result.Issue);
            Assert.That(result.Summary, Is.EqualTo(LONG_SUMMARY), "The longer summary is complete.");
        }
    }

    [Test]
    public async Task ACompleteShorteningReplacesTheLongerSummary()
    {
        this.server.Answers(LONG_SUMMARY);
        this.server.Answers("They compared bicycles.");

        var result = await this.SummarizeAsync(this.server.CreateProviderSettings(SMALL_WINDOW));

        Assert.That(result.Summary, Is.EqualTo("They compared bicycles."));
    }

    [TestCase("# Travel pol", "length", EarlyAnswerEndReason.OUTPUT_LIMIT)]
    [TestCase("", "content_filter", EarlyAnswerEndReason.CONTENT_FILTER)]
    public async Task APageWhoseCleaningWasCutOffStaysAsItCame(string answer, string finishReason, EarlyAnswerEndReason reason)
    {
        this.server.Answers(answer, finishReason);

        var result = await this.CreateCleaner().RunAsync(new TextContentCleaningRequest(PAGE, PAGE_URL), new AIOperationContext(this.server.CreateProviderSettings()));

        using (Assert.EnterMultipleScope())
        {
            Assert.That(result.Markdown, Is.EqualTo(PAGE));
            Assert.That(result.IsCleaned, Is.False);
            Assert.That(result.EarlyEnd?.Reason, Is.EqualTo(reason));
        }
    }

    [Test]
    public async Task ACompletelyCleanedPageCounts()
    {
        this.server.Answers("# Travel policy\n\nTrips need an approval.");

        var result = await this.CreateCleaner().RunAsync(new TextContentCleaningRequest(PAGE, PAGE_URL), new AIOperationContext(this.server.CreateProviderSettings()));

        Assert.That(result, Is.EqualTo(new TextContentCleaningResult("# Travel policy\n\nTrips need an approval.", true)));
    }

    [Test]
    public async Task TheReaderOfWebContentLearnsWhyThePageStayedUncleaned()
    {
        using var webServer = new LoopbackWebServer();
        var provider = this.server.CreateProviderSettings();
        this.settingsManager.ConfigurationData.Providers.Add(provider);
        this.server.Answers("The travel", "length");

        var service = new WebContentImportService(new WebPageRetrievalService(new HTMLParser()), this.guardService, this.CreateCleaner(), new AIOperationProviderResolver(this.settingsManager, NullLogger<AIOperationProviderResolver>.Instance), this.settingsManager, NullLogger<WebContentImportService>.Instance);
        var field = new ImportTarget(new ImportOwner(ImportOwnerKind.ASSISTANT, "TRANSLATION_ASSISTANT:test"), "primary");
        var ended = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        service.StateChanged += owner =>
        {
            if (!service.IsBusy(owner))
                ended.TrySetResult();
        };

        Assert.That(service.TryStart(field, new WebContentImportRequest(webServer.Address("/page").ToString(), CleanContent: true, provider)), Is.True);
        await ended.Task.WaitAsync(TimeSpan.FromSeconds(30));
        var result = service.TryTakeResult(field);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(result?.Issue, Is.EqualTo(WebContentImportIssue.NOT_CLEANED_INCOMPLETE_ANSWER), result?.ErrorMessage);
            Assert.That(result?.ErrorMessage, Is.EqualTo(EarlyAnswerEndReason.OUTPUT_LIMIT.ResultFailure));
            Assert.That(result?.Markdown, Does.Contain("travel policy"), "The page arrives whole, as it was loaded.");
        }
    }

    private TextContentCleaningOperation CreateCleaner() => new(NullLogger<TextContentCleaningOperation>.Instance, this.settingsManager);

    /// <summary>
    /// Summarizes the first exchange of a chat with two of them.
    /// </summary>
    private Task<ConversationSummaryResult> SummarizeAsync(AIStudio.Settings.Provider provider)
    {
        var chat = new ChatThread
        {
            ChatId = Guid.NewGuid(),
            Blocks =
            [
                Block(ChatRole.USER, "Which bicycle is the oldest one?", 1),
                Block(ChatRole.AI, "The red one.", 2),
                Block(ChatRole.USER, "Which one is the lightest?", 3),
                Block(ChatRole.AI, "The blue one.", 4),
            ],
        };

        var operation = new ConversationSummaryOperation(
            new ConversationTokenCounter(this.rustService, null!, NullLogger<ConversationTokenCounter>.Instance),
            this.guardService,
            new AttachedImageService(this.settingsManager, null!, null!, this.guardService, MessageBus.INSTANCE, NullLogger<AttachedImageService>.Instance),
            NullLogger<ConversationSummaryOperation>.Instance,
            this.settingsManager);

        return operation.RunAsync(new ConversationSummaryRequest(chat, ChatCompressionPlan.Of(chat, 0, draftIsEmpty: true)!, string.Empty, 4_000, ContextWindow.UNKNOWN, null), new AIOperationContext(provider));
    }

    private static ContentBlock Block(ChatRole role, string text, int minute) => new()
    {
        Time = new DateTimeOffset(2026, 12, 26, 10, minute, 0, TimeSpan.Zero),
        ContentType = ContentType.TEXT,
        Role = role,
        Content = new ContentText { Text = text },
    };
}