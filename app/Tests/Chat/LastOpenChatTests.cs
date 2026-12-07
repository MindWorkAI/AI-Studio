using AIStudio.Chat;
using AIStudio.Tools;

namespace AIStudio.Tests.Chat;

/// <summary>
/// Checks how the chat page shows the chat again which was open when the user left it.
/// </summary>
[TestFixture]
public sealed class LastOpenChatTests
{
    private static ChatThread NewThread() => new() { ChatId = Guid.NewGuid(), WorkspaceId = Guid.NewGuid() };

    [Test]
    public void ANewChatWithoutAThreadStaysNew()
    {
        var startedMessage = new ChatDraft();
        startedMessage.SetText("Summarize the meeting");
        var lastOpenChat = LastOpenChat.OfNewChat("chosen-chat-template", startedMessage);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(lastOpenChat.ChooseRestore(isStoredNow: false), Is.EqualTo(LastOpenChatRestore.CONTINUE_NEW_CHAT));
            Assert.That(lastOpenChat.ChosenChatTemplateId, Is.EqualTo("chosen-chat-template"));
            Assert.That(lastOpenChat.StartedMessage, Is.SameAs(startedMessage));
        }
    }

    [Test]
    public void ANewChatWithoutAnythingOfTheUserStaysNewAsWell()
    {
        var lastOpenChat = LastOpenChat.OfNewChat(chosenChatTemplateId: null, startedMessage: null);
        Assert.That(lastOpenChat.ChooseRestore(isStoredNow: false), Is.EqualTo(LastOpenChatRestore.CONTINUE_NEW_CHAT), "The chat template preselected for new chats fills it, as before.");
    }

    [Test]
    public void ASavedChatWithoutChangesIsReadFromTheDiskAgain()
    {
        var lastOpenChat = new LastOpenChat(NewThread(), WasStored: true, HasUnsavedChanges: false);
        Assert.That(lastOpenChat.ChooseRestore(isStoredNow: true), Is.EqualTo(LastOpenChatRestore.LOAD_FROM_DISK));
    }

    [Test]
    public void ASavedChatWithUnsavedChangesComesBackFromMemory()
    {
        var lastOpenChat = new LastOpenChat(NewThread(), WasStored: true, HasUnsavedChanges: true);
        Assert.That(lastOpenChat.ChooseRestore(isStoredNow: true), Is.EqualTo(LastOpenChatRestore.TAKE_FROM_MEMORY));
    }

    [Test]
    public void ASavedChatWhichIsGoneNowStartsANewChat()
    {
        using (Assert.EnterMultipleScope())
        {
            Assert.That(new LastOpenChat(NewThread(), WasStored: true, HasUnsavedChanges: false).ChooseRestore(isStoredNow: false), Is.EqualTo(LastOpenChatRestore.START_NEW_CHAT));
            Assert.That(new LastOpenChat(NewThread(), WasStored: true, HasUnsavedChanges: true).ChooseRestore(isStoredNow: false), Is.EqualTo(LastOpenChatRestore.START_NEW_CHAT));
        }
    }

    [Test]
    public void AChatWhichWasNeverSavedComesBackFromMemory()
    {
        using (Assert.EnterMultipleScope())
        {
            Assert.That(new LastOpenChat(NewThread(), WasStored: false, HasUnsavedChanges: false).ChooseRestore(isStoredNow: false), Is.EqualTo(LastOpenChatRestore.TAKE_FROM_MEMORY));
            Assert.That(new LastOpenChat(NewThread(), WasStored: false, HasUnsavedChanges: true).ChooseRestore(isStoredNow: false), Is.EqualTo(LastOpenChatRestore.TAKE_FROM_MEMORY));
        }
    }

    [Test]
    public void AChatOpenBeforeARestartIsReadFromTheDisk()
    {
        var location = new LoadChat(Guid.NewGuid(), Guid.NewGuid());
        var lastOpenChat = LastOpenChat.OfStoredChat(location);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(lastOpenChat.Location, Is.EqualTo(location));
            Assert.That(lastOpenChat.ChooseRestore(isStoredNow: true), Is.EqualTo(LastOpenChatRestore.LOAD_FROM_DISK));
            Assert.That(lastOpenChat.ChooseRestore(isStoredNow: false), Is.EqualTo(LastOpenChatRestore.START_NEW_CHAT), "A chat which was deleted, or never saved, does not come back after a restart.");
        }
    }

    [Test]
    public void AChatWithAThreadIsWhereItsThreadSays()
    {
        var thread = NewThread();
        var lastOpenChat = new LastOpenChat(thread, WasStored: true, HasUnsavedChanges: false);
        Assert.That(lastOpenChat.Location, Is.EqualTo(new LoadChat(thread.WorkspaceId, thread.ChatId)));
    }

    [Test]
    public void AChatSavedOnlyAfterLeavingIsReadFromTheDisk()
    {
        var lastOpenChat = new LastOpenChat(NewThread(), WasStored: false, HasUnsavedChanges: false);
        Assert.That(lastOpenChat.ChooseRestore(isStoredNow: true), Is.EqualTo(LastOpenChatRestore.LOAD_FROM_DISK));
    }
}