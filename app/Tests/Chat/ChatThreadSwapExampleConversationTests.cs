using AIStudio.Chat;
using AIStudio.Provider;
using AIStudio.Settings;
using AIStudio.Settings.DataModel;

namespace AIStudio.Tests.Chat;

/// <summary>
/// Checks how a new chat takes the example conversation of another chat template, one of the two ways its restrictions loosen.
/// </summary>
/// <remarks>
/// Before its first message, a new chat is restricted only by the example conversation of its template
/// and by the texts sent into its draft. Picking another template takes the conversation out, so nothing
/// of the template before may stay, while a text sent in keeps what it demands as long as it can still be
/// there. Everywhere else, restrictions only tighten, so a slip here would hand content to a provider or a
/// tool which its source kept from it. The other way is checked by ChatThreadForgetTextsSentInTests.
/// </remarks>
[TestFixture]
public sealed class ChatThreadSwapExampleConversationTests
{
    private static readonly ChatRestrictions FROM_MAILBOX = new(ConfidenceLevel.HIGH, DataSourceSecurity.SELF_HOSTED, new(OutboundDataRestriction.ONLY_CONFIGURED_SERVICES, OutboundDataOrigin.MAILBOX, "5c9e2a7b-3f1d-4e8a-b6c4-2d7f9a1e3b5c"), []);

    [Test]
    public void TheTemplateBeforeLeavesNothingBehind()
    {
        var chat = new ChatThread { IsNewChat = true };
        TemplateWith("Summarize the minutes of the board.", FROM_MAILBOX).AddExampleConversationTo(chat);
        var nextTemplate = TemplateWith("Translate the following text:", null);

        chat.SwapExampleConversation(nextTemplate, hasTextOfUser: true);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(chat.CaptureRestrictions().DemandsAnything, Is.False, "A text the user typed brought nothing along.");
            Assert.That(chat.Blocks.Select(block => ((ContentText)block.Content!).Text), Is.EqualTo(new[] { "Translate the following text:" }));
        }
    }

    [Test]
    public void TheNextTemplateBringsWhatItDemands()
    {
        var chat = new ChatThread { IsNewChat = true };

        chat.SwapExampleConversation(TemplateWith("Summarize the minutes of the board.", FROM_MAILBOX), hasTextOfUser: false);

        Assert.That(chat.CaptureRestrictions().HoldsInternalContent, Is.True);
    }

    [Test]
    public void ATextSentInKeepsWhatItDemands()
    {
        var chat = new ChatThread { IsNewChat = true };
        chat.Draft.SetText("The result of an assistant.");
        chat.Draft.RequireRestrictions(FROM_MAILBOX);
        chat.RequireRestrictions(FROM_MAILBOX);

        chat.SwapExampleConversation(ChatTemplate.NO_CHAT_TEMPLATE, hasTextOfUser: true);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(chat.RequiredProviderConfidence, Is.EqualTo(ConfidenceLevel.HIGH));
            Assert.That(chat.DataSecurity, Is.EqualTo(DataSourceSecurity.SELF_HOSTED));
            Assert.That(chat.RequiredOutboundDataRestriction, Is.EqualTo(FROM_MAILBOX.OutboundData));
        }
    }

    [Test]
    public void WithoutTextOfTheUserNothingOfTheTextsSentInIsLeft()
    {
        var chat = new ChatThread { IsNewChat = true };
        chat.Draft.RequireRestrictions(FROM_MAILBOX);
        chat.RequireRestrictions(FROM_MAILBOX);

        chat.SwapExampleConversation(ChatTemplate.NO_CHAT_TEMPLATE, hasTextOfUser: false);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(chat.CaptureRestrictions().DemandsAnything, Is.False);
            Assert.That(chat.Draft.Restrictions.DemandsAnything, Is.False, "A text the user types afterward brings nothing along either.");
        }
    }

    [Test]
    public void AChatWhichWasSentKeepsItsMessagesAndWhatItDemands()
    {
        var chat = new ChatThread { IsNewChat = false };
        TemplateWith("Summarize the minutes of the board.", FROM_MAILBOX).AddExampleConversationTo(chat);

        chat.SwapExampleConversation(ChatTemplate.NO_CHAT_TEMPLATE, hasTextOfUser: false);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(chat.Blocks, Has.Count.EqualTo(1));
            Assert.That(chat.CaptureRestrictions().HoldsInternalContent, Is.True);
        }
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