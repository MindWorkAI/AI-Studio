using AIStudio.Chat;
using AIStudio.Provider;
using AIStudio.Settings;
using AIStudio.Settings.DataModel;

namespace AIStudio.Tests.Chat;

/// <summary>
/// Checks how a new chat lets go of what the texts sent into its draft demanded, once the user emptied the message, one of the two ways its restrictions loosen.
/// </summary>
/// <remarks>
/// A text sent into a new chat, such as a message of a chat which read mails, demands of the new chat
/// what it demanded where it was written. Once the user removed every text of their own, nothing of it
/// is left, while the example conversation of the template still demands what its messages carry. The
/// other way is checked by ChatThreadSwapExampleConversationTests.
/// </remarks>
[TestFixture]
public sealed class ChatThreadForgetTextsSentInTests
{
    private static readonly ChatRestrictions FROM_MAILBOX = new(ConfidenceLevel.HIGH, DataSourceSecurity.SELF_HOSTED, new(OutboundDataRestriction.ONLY_CONFIGURED_SERVICES, OutboundDataOrigin.MAILBOX, "5c9e2a7b-3f1d-4e8a-b6c4-2d7f9a1e3b5c"), []);
    private static readonly ChatRestrictions FROM_WIKI = new(ConfidenceLevel.MEDIUM, DataSourceSecurity.NOT_SPECIFIED, OutboundDataRequirement.NONE, []);

    [Test]
    public void AnEmptiedMessageDemandsNothingOfTheTextsSentIn()
    {
        var chat = NewChatWithTextSentIn();

        chat.ForgetTextsSentIn();

        using (Assert.EnterMultipleScope())
        {
            Assert.That(chat.CaptureRestrictions().DemandsAnything, Is.False);
            Assert.That(chat.Draft.Restrictions.DemandsAnything, Is.False, "A text the user types afterward brings nothing along either.");
        }
    }

    [Test]
    public void TheExampleConversationKeepsWhatItDemands()
    {
        var chat = NewChatWithTextSentIn();
        TemplateWith("Summarize the pages of the wiki.", FROM_WIKI).AddExampleConversationTo(chat);

        chat.ForgetTextsSentIn();

        using (Assert.EnterMultipleScope())
        {
            Assert.That(chat.RequiredProviderConfidence, Is.EqualTo(ConfidenceLevel.MEDIUM), "The messages of the template are still in the chat.");
            Assert.That(chat.DataSecurity, Is.EqualTo(DataSourceSecurity.NOT_SPECIFIED), "Nothing of the mails is left.");
            Assert.That(chat.RequiredOutboundDataRestriction, Is.EqualTo(OutboundDataRequirement.NONE));
        }
    }

    [Test]
    public void AChatWhichWasSentKeepsWhatItDemands()
    {
        var chat = NewChatWithTextSentIn();
        chat.IsNewChat = false;

        chat.ForgetTextsSentIn();

        Assert.That(chat.CaptureRestrictions().HoldsInternalContent, Is.True, "Its messages may hold the text sent in.");
    }

    [Test]
    public void WithoutTextsSentInNothingChanges()
    {
        var chat = new ChatThread { IsNewChat = true };
        chat.RequireRestrictions(FROM_MAILBOX);

        chat.ForgetTextsSentIn();

        Assert.That(chat.CaptureRestrictions().HoldsInternalContent, Is.True, "Only the texts sent into the draft are let go of.");
    }

    private static ChatThread NewChatWithTextSentIn()
    {
        var chat = new ChatThread { IsNewChat = true };
        chat.Draft.SetText("A message of a chat which read mails.");
        chat.Draft.RequireRestrictions(FROM_MAILBOX);
        chat.RequireRestrictions(FROM_MAILBOX);
        return chat;
    }

    private static ChatTemplate TemplateWith(string message, ChatRestrictions? originRestrictions) => new()
    {
        Id = Guid.NewGuid().ToString(),
        Name = message,
        ExampleConversation =
        [
            new ContentBlock
            {
                ContentType = ContentType.TEXT,
                Role = ChatRole.USER,
                Content = new ContentText { Text = message },
                OriginRestrictions = originRestrictions,
            },
        ],
    };
}