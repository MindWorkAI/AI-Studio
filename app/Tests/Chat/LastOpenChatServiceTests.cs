using AIStudio.Chat;
using AIStudio.Settings;
using AIStudio.Settings.DataModel;
using AIStudio.Tools;

using Microsoft.Extensions.Logging.Abstractions;

namespace AIStudio.Tests.Chat;

/// <summary>
/// Checks that the chat page gets the chat which was open when it was left once, and only once, and
/// that the location of the open chat outlasts a restart only when the user wants it to.
/// </summary>
/// <remarks>
/// The page creates its chat component anew whenever the workspace sidebar is shown or hidden. A second
/// component which got the chat as well would replace the chat the user works on with an old one.
/// </remarks>
[TestFixture]
public sealed class LastOpenChatServiceTests
{
    private SettingsManager settingsManager = null!;

    private DataChat ChatSettings => this.settingsManager.ConfigurationData.Chat;

    [SetUp]
    public void CreateSettings() => this.settingsManager = new SettingsManager(NullLogger<SettingsManager>.Instance, null!);

    private static ChatThread NewThread() => new() { ChatId = Guid.NewGuid(), WorkspaceId = Guid.NewGuid() };

    [Test]
    public void NothingIsHandedOverBeforeThePageWasLeft()
    {
        var service = new LastOpenChatService(this.settingsManager);
        Assert.That(service.Take(), Is.Null);
    }

    [Test]
    public void TheRememberedChatIsHandedOverOnlyOnce()
    {
        var service = new LastOpenChatService(this.settingsManager);
        var lastOpenChat = new LastOpenChat(NewThread(), WasStored: true, HasUnsavedChanges: false);
        service.Remember(lastOpenChat);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(service.Take(), Is.SameAs(lastOpenChat));
            Assert.That(service.Take(), Is.Null);
        }
    }

    [Test]
    public void TheChatLeftLastIsHandedOver()
    {
        var service = new LastOpenChatService(this.settingsManager);
        var leftFirst = new LastOpenChat(NewThread(), WasStored: true, HasUnsavedChanges: false);
        var leftLast = LastOpenChat.OfNewChat(chosenChatTemplateId: null, startedMessage: null);
        service.Remember(leftFirst);
        service.Remember(leftLast);

        Assert.That(service.Take(), Is.SameAs(leftLast));
    }

    [Test]
    public void TheChatOpenBeforeARestartComesBackOnce()
    {
        var location = new LoadChat(Guid.NewGuid(), Guid.NewGuid());
        this.ChatSettings.ReturnBehavior = ChatPageReturnBehavior.REOPEN_LAST_CHAT_AFTER_RESTART;
        this.ChatSettings.LastOpenChatLocation = location;
        var service = new LastOpenChatService(this.settingsManager);

        var first = service.Take();
        using (Assert.EnterMultipleScope())
        {
            Assert.That(first?.Location, Is.EqualTo(location));
            Assert.That(first?.ChooseRestore(isStoredNow: true), Is.EqualTo(LastOpenChatRestore.LOAD_FROM_DISK));
            Assert.That(service.Take(), Is.Null, "Returning to the page later shows what was left then, not the chat of the last start.");
        }
    }

    [Test]
    public void TheChatOpenBeforeARestartStaysBehindUntilAIStudioClosesOnly()
    {
        this.ChatSettings.ReturnBehavior = ChatPageReturnBehavior.REOPEN_LAST_CHAT;
        this.ChatSettings.LastOpenChatLocation = new LoadChat(Guid.NewGuid(), Guid.NewGuid());
        var service = new LastOpenChatService(this.settingsManager);

        Assert.That(service.Take(), Is.Null);
    }

    [Test]
    public void TheLocationOfTheOpenChatIsKeptOnlyForARestart()
    {
        var chat = NewThread();
        var service = new LastOpenChatService(this.settingsManager);

        this.ChatSettings.ReturnBehavior = ChatPageReturnBehavior.REOPEN_LAST_CHAT_AFTER_RESTART;
        using (Assert.EnterMultipleScope())
        {
            Assert.That(service.KeepLocationOf(chat), Is.True);
            Assert.That(this.ChatSettings.LastOpenChatLocation, Is.EqualTo(new LoadChat(chat.WorkspaceId, chat.ChatId)));
            Assert.That(service.KeepLocationOf(chat), Is.False, "Every render notes the open chat, but only a change is worth storing the settings.");
        }

        this.ChatSettings.ReturnBehavior = ChatPageReturnBehavior.REOPEN_LAST_CHAT;
        using (Assert.EnterMultipleScope())
        {
            Assert.That(service.KeepLocationOf(chat), Is.True);
            Assert.That(this.ChatSettings.LastOpenChatLocation, Is.Null, "Nobody asked for the chat after a restart, so the settings do not keep where it is.");
        }
    }

    [Test]
    public void ANewChatLeavesNoLocationBehind()
    {
        this.ChatSettings.ReturnBehavior = ChatPageReturnBehavior.REOPEN_LAST_CHAT_AFTER_RESTART;
        this.ChatSettings.LastOpenChatLocation = new LoadChat(Guid.NewGuid(), Guid.NewGuid());
        var service = new LastOpenChatService(this.settingsManager);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(service.KeepLocationOf(null), Is.True);
            Assert.That(this.ChatSettings.LastOpenChatLocation, Is.Null, "After a restart, the page starts with a new chat, as it was left.");
        }
    }
}