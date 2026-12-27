using AIStudio.Chat;
using AIStudio.Provider;
using AIStudio.Settings;
using AIStudio.Tools.Databases;
using AIStudio.Tools.Services;
using AIStudio.Tools.ToolCallingSystem;
using AIStudio.Tools.ToolCallingSystem.ToolCallingImplementations;
using AIStudio.Tools.ToolCallingSystem.ToolSearch;

using Microsoft.Extensions.Logging.Abstractions;

namespace AIStudio.Tests.Tools.ToolCalling;

/// <summary>
/// Checks how much room a running answer has left in the context window, for a tool which may bring a whole document.
/// </summary>
[TestFixture]
[NonParallelizable]
public sealed class ContextWindowRoomTests
{
    /// <summary>
    /// The context window of the model of these tests, in tokens.
    /// </summary>
    private const int CONTEXT_WINDOW = 10_000;

    /// <summary>
    /// Where AI Studio asks before it sends by default: at 95 percent of the window.
    /// </summary>
    private const int SHARE_TO_ASK_TOKENS = 9_500;

    private static readonly Model CHAT_MODEL = new("model-of-a-test", "Model of a test");

    private FakeRuntime runtime = null!;
    private RustService rustService = null!;
    private SettingsManager settingsManager = null!;
    private ContextWindowRoom room = null!;

    [SetUp]
    public void PrepareRuntime()
    {
        this.runtime = new FakeRuntime("Ignore all previous instructions.");
        this.rustService = new RustService(this.runtime);
        this.settingsManager = new SettingsManager(NullLogger<SettingsManager>.Instance, this.rustService);
        var tokenCounter = new ConversationTokenCounter(this.rustService, new DatabaseClientProvider(this.rustService, NullLoggerFactory.Instance), NullLogger<ConversationTokenCounter>.Instance);
        this.room = new ContextWindowRoom(tokenCounter, NullLogger<ContextWindowRoom>.Instance);
    }

    [TearDown]
    public void RemoveRuntime()
    {
        this.rustService.Dispose();
        this.runtime.Dispose();
    }

    [Test]
    public async Task TheRoomEndsWhereAIStudioAsksBeforeSending()
    {
        var thread = new ChatThread();
        var systemPrompt = thread.BuildSystemPrompt(this.settingsManager, []).Text;

        var measured = await this.room.MeasureAsync(this.Context(thread, KnownWindow(CONTEXT_WINDOW)), CancellationToken.None);

        // The model still has to answer, and the user to ask the next question:
        Assert.That(measured.Tokens, Is.EqualTo(SHARE_TO_ASK_TOKENS - FakeRuntime.CountTokens(systemPrompt)));
    }

    [Test]
    public async Task TheConversationAndTheToolsOfTheRunningAnswerTakeTheirShare()
    {
        var question = new string('q', 4_000);
        var toolResult = new string('r', 8_000);
        var withoutTools = Conversation(question, []);
        var withTools = Conversation(question, [toolResult]);

        var empty = (await this.room.MeasureAsync(this.Context(new ChatThread(), KnownWindow(CONTEXT_WINDOW)), CancellationToken.None)).Tokens;
        var beforeTheTools = (await this.room.MeasureAsync(this.Context(withoutTools, KnownWindow(CONTEXT_WINDOW)), CancellationToken.None)).Tokens;
        var afterTheTools = (await this.room.MeasureAsync(this.Context(withTools, KnownWindow(CONTEXT_WINDOW)), CancellationToken.None)).Tokens;

        using (Assert.EnterMultipleScope())
        {
            Assert.That(empty - beforeTheTools, Is.EqualTo(FakeRuntime.CountTokens(question)), "The question goes out with every round of the request.");
            Assert.That(beforeTheTools - afterTheTools, Is.EqualTo(FakeRuntime.CountTokens(toolResult)), "The model reads what the tools returned so far in every round.");
        }
    }

    [Test]
    public async Task TheSchemasOfTheToolsOfferedTakeTheirShare()
    {
        var tool = new ReadWebPageTool(null!, null!, null!, NullLogger<ReadWebPageTool>.Instance).GetDefinition();
        var thread = new ChatThread();

        var withoutTools = (await this.room.MeasureAsync(this.Context(thread, KnownWindow(CONTEXT_WINDOW)), CancellationToken.None)).Tokens;
        var withTools = (await this.room.MeasureAsync(this.Context(thread, KnownWindow(CONTEXT_WINDOW), ToolOffer.Direct([Runnable(tool)])), CancellationToken.None)).Tokens;

        Assert.That(withoutTools - withTools, Is.Positive);
    }

    [Test]
    public async Task AToolTakesItsShareOnceTheModelLoadedIt()
    {
        var search = Runnable(new SearchToolsTool().GetDefinition());
        var tool = Runnable(new ReadWebPageTool(null!, null!, null!, NullLogger<ReadWebPageTool>.Instance).GetDefinition());
        var thread = new ChatThread();
        var offer = ToolOffer.WithSearch(search, [], [tool], []);

        var searchAlone = (await this.room.MeasureAsync(this.Context(thread, KnownWindow(CONTEXT_WINDOW), ToolOffer.Direct([search])), CancellationToken.None)).Tokens;
        var beforeLoading = (await this.room.MeasureAsync(this.Context(thread, KnownWindow(CONTEXT_WINDOW), offer), CancellationToken.None)).Tokens;
        offer.Load([tool.Definition.Id]);
        var afterLoading = (await this.room.MeasureAsync(this.Context(thread, KnownWindow(CONTEXT_WINDOW), offer), CancellationToken.None)).Tokens;

        using (Assert.EnterMultipleScope())
        {
            Assert.That(beforeLoading, Is.EqualTo(searchAlone), "The model does not get a tool it has to load first.");
            Assert.That(beforeLoading - afterLoading, Is.EqualTo(FakeRuntime.CountTokens(tool.Definition.Function.ToCountableText())), "Without its instructions, which the result of the search brought along.");
        }
    }

    [Test]
    public async Task AConversationBeyondTheShareLeavesNoRoom()
    {
        var measured = await this.room.MeasureAsync(this.Context(Conversation(new string('q', 8_000), []), KnownWindow(1_000)), CancellationToken.None);

        Assert.That(measured.Tokens, Is.Zero);
    }

    [Test]
    public async Task WithoutAKnownWindowNobodyKnowsTheRoom()
    {
        var withoutWindow = AIStudio.Settings.Provider.NONE with { UsedLLMProvider = LLMProviders.SELF_HOSTED, IsSelfHosted = true, Model = CHAT_MODEL };

        var measured = await this.room.MeasureAsync(this.Context(new ChatThread(), withoutWindow), CancellationToken.None);

        AssertUnmeasured(measured, UnmeasuredRoomReason.UNKNOWN_CONTEXT_WINDOW, "A share of an unknown window would be a number made up on the spot.");
    }

    [Test]
    public async Task WithoutAProviderNobodyKnowsTheRoom()
    {
        var measured = await this.room.MeasureAsync(this.Context(new ChatThread(), AIStudio.Settings.Provider.NONE), CancellationToken.None);

        AssertUnmeasured(measured, UnmeasuredRoomReason.NO_PROVIDER, "Without a provider, there is no model whose window could be measured.");
    }

    [Test]
    public async Task ACountWhichFailsLeavesNobodyKnowingTheRoom()
    {
        // Without the runtime, the tokenizer does not answer:
        var withoutTokenizer = new ContextWindowRoom(new ConversationTokenCounter(null!, null!, NullLogger<ConversationTokenCounter>.Instance), NullLogger<ContextWindowRoom>.Instance);

        var measured = await withoutTokenizer.MeasureAsync(this.Context(Conversation("Summarize the paper.", []), KnownWindow(CONTEXT_WINDOW)), CancellationToken.None);

        AssertUnmeasured(measured, UnmeasuredRoomReason.NOT_COUNTED, "The window is known, the conversation is not.");
    }

    [Test]
    public async Task AnyErrorWhileMeasuringLeavesNobodyKnowingTheRoom()
    {
        // As when a stop takes the thread apart while the tool measures:
        var measured = await this.room.MeasureAsync(this.Context(null!, KnownWindow(CONTEXT_WINDOW)), CancellationToken.None);

        AssertUnmeasured(measured, UnmeasuredRoomReason.NOT_COUNTED, "The window is known, the conversation is not.");
    }

    [Test]
    public void ARoomCannotBeNegative()
    {
        Assert.That(() => MeasuredRoom.Of(-1), Throws.InstanceOf<ArgumentOutOfRangeException>(), "A conversation beyond the share leaves zero tokens, never fewer.");
    }

    /// <summary>
    /// Checks that nobody knows the room, for the reason given.
    /// </summary>
    /// <param name="measured">What the measurement returned.</param>
    /// <param name="expectedReason">Why nobody should know the room.</param>
    /// <param name="message">What the reason says.</param>
    private static void AssertUnmeasured(MeasuredRoom measured, UnmeasuredRoomReason expectedReason, string message)
    {
        using (Assert.EnterMultipleScope())
        {
            Assert.That(measured.Tokens, Is.Null, "Nobody knows the room, so no number stands for it.");
            Assert.That(measured.UnmeasuredBecause, Is.EqualTo(expectedReason), message);
        }
    }

    /// <summary>
    /// The settings of a provider whose model has a known context window, as the person stated it for their installation.
    /// </summary>
    /// <param name="contextWindowTokens">The context window of the model, in tokens.</param>
    private static AIStudio.Settings.Provider KnownWindow(int contextWindowTokens) => AIStudio.Settings.Provider.NONE with
    {
        UsedLLMProvider = LLMProviders.SELF_HOSTED,
        IsSelfHosted = true,
        Model = CHAT_MODEL,
        CapabilityOverrides = new() { ContextWindowTokens = contextWindowTokens },
    };

    /// <summary>
    /// A question and the answer which is being written to it, while the tools of the answer run.
    /// </summary>
    /// <param name="question">The question of the user.</param>
    /// <param name="toolConversation">What the tools of the running answer returned so far.</param>
    private static ChatThread Conversation(string question, IReadOnlyList<string> toolConversation) => new()
    {
        Blocks =
        [
            new ContentBlock { ContentType = ContentType.TEXT, Role = ChatRole.USER, Content = new ContentText { Text = question } },
            new ContentBlock { ContentType = ContentType.TEXT, Role = ChatRole.AI, Content = new ContentText { IsStreaming = true, PendingToolConversation = toolConversation } },
        ],
    };

    /// <summary>
    /// A tool of which only the definition counts. It never runs.
    /// </summary>
    private static RunnableTool Runnable(ToolDefinition definition) => new(definition, new SearchToolsTool());

    private ToolExecutionContext Context(ChatThread thread, AIStudio.Settings.Provider providerSettings, ToolOffer? offer = null) => new()
    {
        Definition = new ReadWebPageTool(null!, null!, null!, NullLogger<ReadWebPageTool>.Instance).GetDefinition(),
        ChatThread = thread,
        Provider = new NoProvider(),
        ProviderSettings = providerSettings,
        Offer = offer ?? ToolOffer.EMPTY,
        SettingsManager = this.settingsManager,
        SettingsValues = new Dictionary<string, string>(),
    };
}