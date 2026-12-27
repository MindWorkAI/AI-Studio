using System.Collections.Concurrent;

using AIStudio.Chat;
using AIStudio.Chat.Embedded;
using AIStudio.Provider;
using AIStudio.Settings;
using AIStudio.Tools;
using AIStudio.Tools.AssistantSessions;

using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;

namespace AIStudio.Tests.Chat.Embedded;

/// <summary>
/// Checks that a tool call in a chat which an assistant shows on its own page waits for the user, and that the user
/// learns about it also where they do not look.
/// </summary>
/// <remarks>
/// Without the confirmation, every call which needs one would fail with nobody to confirm, e.g., each web search in a
/// step of the BeyondFacts Lab. A call which waits unnoticed would hold the chat forever instead. The tool calling loop
/// finds the session by the ID of the thread it runs for, which may be a copy the assistant made for the request.
/// </remarks>
[TestFixture]
[NonParallelizable]
public sealed class EmbeddedChatToolApprovalTests
{
    private const AIStudio.Tools.Components COMPONENT = AIStudio.Tools.Components.MODEL_COMPARISON_ASSISTANT;

    private readonly NotificationRecorder notifications = new();

    private SettingsManager settingsManager = null!;
    private ServiceProvider serviceProvider = null!;
    private IServiceProvider previousServiceProvider = null!;
    private AIStudio.Settings.Provider provider = null!;

    [SetUp]
    public void CreateSettings()
    {
        this.settingsManager = new SettingsManager(NullLogger<SettingsManager>.Instance, null!);
        this.previousServiceProvider = Program.SERVICE_PROVIDER;
        this.serviceProvider = new ServiceCollection().AddSingleton(this.settingsManager).BuildServiceProvider();
        Program.SERVICE_PROVIDER = this.serviceProvider;

        this.provider = new AIStudio.Settings.Provider(1, Guid.NewGuid().ToString(), "Instance 1", LLMProviders.DEEP_SEEK, new("test-model", null));

        //
        // The bus is static state of the whole application, which is why this fixture does not run alongside others,
        // and why the recorder leaves it again after every test:
        //
        this.notifications.Keys.Clear();
        MessageBus.INSTANCE.RegisterComponent(this.notifications);
        MessageBus.INSTANCE.ApplyFilters(this.notifications, [], [Event.SHOW_WARNING]);
    }

    [TearDown]
    public void RestoreApplicationState()
    {
        MessageBus.INSTANCE.Unregister(this.notifications);
        Program.SERVICE_PROVIDER = this.previousServiceProvider;
        this.serviceProvider.Dispose();
    }

    [Test]
    public async Task TheRequestOfAChatWaitsForTheUserToConfirm()
    {
        var asksForConfirmation = false;
        var chatId = Guid.NewGuid();
        var service = this.CreateService(new AssistantSessionService(MessageBus.INSTANCE), (_, answer, thread, _) =>
        {
            asksForConfirmation = thread.RuntimeAsksForToolApproval;
            answer.Text = "An answer.";
            return Task.CompletedTask;
        });

        await service.GetAsync(new InMemoryEmbeddedChatStore(), COMPONENT, chatId, () => new ChatThread());
        await service.SendAsync(chatId, this.Request());

        Assert.That(asksForConfirmation, Is.True, "The answer shows in the chat, so the user can confirm a call there.");
    }

    [Test]
    public async Task AWaitingCallMarksTheChatAlsoWhenTheRequestCarriesACopyOfIt()
    {
        var sessionService = new AssistantSessionService(MessageBus.INSTANCE);
        var asksForConfirmation = false;
        var isWaiting = false;
        var chatId = Guid.NewGuid();
        var service = this.CreateService(sessionService, async (_, answer, thread, _) =>
        {
            asksForConfirmation = thread.RuntimeAsksForToolApproval;

            // As the tool calling loop does, which knows only the thread of the request:
            await sessionService.SetWaitingForToolApprovalAsync(thread.ChatId, true);
            isWaiting = sessionService.GetSnapshots().Any(snapshot => snapshot.Key.Component == COMPONENT && snapshot.IsWaitingForToolApproval);
            await sessionService.SetWaitingForToolApprovalAsync(thread.ChatId, false);
            answer.Text = "An answer.";
        });

        // The BeyondFacts Lab sends a copy which carries the images of the material, see BflConversationService.ForRequest:
        var preparation = EmbeddedChatPreparation.READY with { ThreadForRequest = thread => thread with { Blocks = [.. thread.Blocks] } };
        await service.GetAsync(new InMemoryEmbeddedChatStore(), COMPONENT, chatId, () => new ChatThread());
        await service.SendAsync(chatId, this.Request() with { PrepareAsync = _ => Task.FromResult(preparation) });

        using (Assert.EnterMultipleScope())
        {
            Assert.That(asksForConfirmation, Is.True, "The copy is what the model answers in.");
            Assert.That(isWaiting, Is.True, "The card of the assistant and the navigation show that the chat waits.");
        }
    }

    [Test]
    public async Task AChatNobodyShowsNotifiesTheUser()
    {
        var chatId = Guid.NewGuid();
        await this.WaitInChatAsync(chatId, showChat: false);

        Assert.That(this.NotificationsOf(chatId), Has.Count.EqualTo(1), "The user works elsewhere and would never learn that the chat waits.");
    }

    [Test]
    public async Task AChatAPageShowsDoesNotNotify()
    {
        var chatId = Guid.NewGuid();
        await this.WaitInChatAsync(chatId, showChat: true);

        Assert.That(this.NotificationsOf(chatId), Is.Empty, "The request stands right in front of the user.");
    }

    /// <summary>
    /// Sends a message whose answer waits once for a confirmation, while a page shows the chat or none does.
    /// </summary>
    private async Task WaitInChatAsync(Guid chatId, bool showChat)
    {
        var sessionService = new AssistantSessionService(MessageBus.INSTANCE);
        var service = this.CreateService(sessionService, async (_, answer, thread, _) =>
        {
            await sessionService.SetWaitingForToolApprovalAsync(thread.ChatId, true);
            await sessionService.SetWaitingForToolApprovalAsync(thread.ChatId, false);
            answer.Text = "An answer.";
        });

        var conversation = await service.GetAsync(new InMemoryEmbeddedChatStore(), COMPONENT, chatId, () => new ChatThread());
        if (showChat)
            service.SetShown(conversation, true);

        await service.SendAsync(chatId, this.Request());
    }

    // The key of a notification names the chat, so the recorder ignores what other parts of the app send meanwhile:
    private List<string> NotificationsOf(Guid chatId) => this.notifications.Keys
        .Where(key => key.Contains(chatId.ToString("D"), StringComparison.Ordinal))
        .ToList();

    private EmbeddedChatService CreateService(AssistantSessionService sessionService, Func<EmbeddedChatRequest, ContentText, ChatThread, CancellationToken, Task> answerAsync) => new(this.settingsManager, sessionService, MessageBus.INSTANCE, NullLogger<EmbeddedChatService>.Instance, answerAsync);

    private EmbeddedChatRequest Request() => new() { Provider = this.provider, Message = new ContentText { Text = "Search the web, please." } };

    /// <summary>
    /// Keeps the keys of the notifications which stay until the user closes them.
    /// </summary>
    private sealed class NotificationRecorder : IMessageBusReceiver
    {
        public ConcurrentQueue<string> Keys { get; } = new();

        public Task ProcessMessage<T>(ComponentBase? sendingComponent, Event triggeredEvent, T? data)
        {
            if (triggeredEvent is Event.SHOW_WARNING && data is DataWarningMessage { Key: { } key })
                this.Keys.Enqueue(key);

            return Task.CompletedTask;
        }

        public Task<MessageBusAnswer<TResult>> ProcessMessageWithResult<TPayload, TResult>(ComponentBase? sendingComponent, Event triggeredEvent, TPayload? data) => Task.FromResult(MessageBusAnswer<TResult>.NONE);
    }
}