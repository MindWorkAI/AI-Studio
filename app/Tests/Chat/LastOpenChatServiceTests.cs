using AIStudio.Chat;

namespace AIStudio.Tests.Chat;

/// <summary>
/// Checks that the chat page gets the chat which was open when it was left once, and only once.
/// </summary>
/// <remarks>
/// The page creates its chat component anew whenever the workspace sidebar is shown or hidden. A second
/// component which got the chat as well would replace the chat the user works on with an old one.
/// </remarks>
[TestFixture]
public sealed class LastOpenChatServiceTests
{
    [Test]
    public void NothingIsHandedOverBeforeThePageWasLeft()
    {
        var service = new LastOpenChatService();
        Assert.That(service.Take(), Is.Null);
    }

    [Test]
    public void TheRememberedChatIsHandedOverOnlyOnce()
    {
        var service = new LastOpenChatService();
        var lastOpenChat = new LastOpenChat(new ChatThread { ChatId = Guid.NewGuid() }, WasStored: true, HasUnsavedChanges: false);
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
        var service = new LastOpenChatService();
        var leftFirst = new LastOpenChat(new ChatThread { ChatId = Guid.NewGuid() }, WasStored: true, HasUnsavedChanges: false);
        var leftLast = new LastOpenChat(null, WasStored: false, HasUnsavedChanges: false);
        service.Remember(leftFirst);
        service.Remember(leftLast);

        Assert.That(service.Take(), Is.SameAs(leftLast));
    }
}