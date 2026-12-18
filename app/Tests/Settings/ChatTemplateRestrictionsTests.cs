using System.Text.Json;
using System.Text.Json.Nodes;

using AIStudio.Chat;
using AIStudio.Provider;
using AIStudio.Settings;
using AIStudio.Settings.DataModel;

namespace AIStudio.Tests.Settings;

/// <summary>
/// Checks that the messages a chat template took from a chat keep what that chat demanded.
/// </summary>
/// <remarks>
/// Such messages may hold whatever the chat read from a mailbox or a data source, and nobody can tell
/// which part of them does. A chat started with the template holds that content again from its first
/// message, so it demands what the chat they came from demanded, as long as the template keeps one of
/// them. A message written by hand demands nothing, so removing the last message of the chat lifts it.
/// </remarks>
[TestFixture]
public sealed class ChatTemplateRestrictionsTests
{
    private const string MAILBOX_ID = "5c9e2a7b-3f1d-4e8a-b6c4-2d7f9a1e3b5c";
    private const string FIRST_MESSAGE = "Summarize the minutes of the board.";

    private static readonly ChatRestrictions FROM_MAILBOX = new(ConfidenceLevel.HIGH, DataSourceSecurity.SELF_HOSTED, new(OutboundDataRestriction.ONLY_CONFIGURED_SERVICES, OutboundDataOrigin.MAILBOX, MAILBOX_ID), []);

    [Test]
    public void AMessageTakenFromAChatCarriesWhatTheChatDemands()
    {
        var chat = new ChatThread { Blocks = [Message(ChatRole.USER, FIRST_MESSAGE)] };
        chat.RequireRestrictions(FROM_MAILBOX);

        var taken = chat.Blocks[0].CloneApartFromChat(chat.CaptureRestrictions(), true);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(taken.OriginRestrictions, Is.Not.Null);
            Assert.That(taken.OriginRestrictions!.ProviderConfidence, Is.EqualTo(ConfidenceLevel.HIGH));
            Assert.That(taken.OriginRestrictions.DataSecurity, Is.EqualTo(DataSourceSecurity.SELF_HOSTED));
            Assert.That(taken.OriginRestrictions.OutboundData, Is.EqualTo(FROM_MAILBOX.OutboundData));
        }
    }

    [Test]
    public void AMessageTakenFromAChatWhichDemandsNothingCarriesNothing()
    {
        var chat = new ChatThread { Blocks = [Message(ChatRole.USER, FIRST_MESSAGE)] };

        var taken = chat.Blocks[0].CloneApartFromChat(chat.CaptureRestrictions(), true);

        Assert.That(taken.OriginRestrictions, Is.Null, "A message of such a chat is stored as before.");
    }

    [Test]
    public void AChatStartedWithTheTemplateDemandsWhatItsMessagesCarry()
    {
        var chat = new ChatThread();

        TemplateFromMailboxChat().AddExampleConversationTo(chat);

        AssertDemandsAsFromMailbox(chat);
    }

    [Test]
    public void AChatStartedWithTheTemplateGetsCopiesOfItsMessages()
    {
        var template = TemplateFromMailboxChat();
        var chat = new ChatThread();

        template.AddExampleConversationTo(chat);
        ((ContentText)chat.Blocks[0].Content!).Text = "Changed in the chat.";

        using (Assert.EnterMultipleScope())
        {
            Assert.That(chat.Blocks, Has.Count.EqualTo(template.ExampleConversation.Count));
            Assert.That(((ContentText)template.ExampleConversation[0].Content!).Text, Is.EqualTo(FIRST_MESSAGE));
        }
    }

    [Test]
    public void AChatWhichDemandsMoreKeepsThatWithATemplateWhichDemandsNothing()
    {
        var chat = new ChatThread();
        chat.RequireRestrictions(FROM_MAILBOX);

        HandWrittenTemplate().AddExampleConversationTo(chat);

        AssertDemandsAsFromMailbox(chat);
    }

    [Test]
    public void ATemplateDemandsWhatItsMessagesCarryAsLongAsOneOfThemIsLeft()
    {
        var template = TemplateFromMailboxChat();
        template.ExampleConversation.Add(Message(ChatRole.USER, "A message written by hand."));

        template.ExampleConversation.RemoveAt(0);
        var withOneMessageOfTheChat = template.CollectRestrictions();

        template.ExampleConversation.RemoveAt(0);
        var withoutMessagesOfTheChat = template.CollectRestrictions();

        using (Assert.EnterMultipleScope())
        {
            Assert.That(withOneMessageOfTheChat.HoldsInternalContent, Is.True);
            Assert.That(withoutMessagesOfTheChat.HoldsInternalContent, Is.False, "Only the message written by hand is left.");
        }
    }

    [Test]
    public void ATemplateDemandsTheStricterOfWhatItsMessagesCarry()
    {
        var template = HandWrittenTemplate();
        template.ExampleConversation[0].OriginRestrictions = new(ConfidenceLevel.MEDIUM, DataSourceSecurity.ALLOW_ANY, OutboundDataRequirement.NONE, []);
        template.ExampleConversation[1].OriginRestrictions = FROM_MAILBOX;

        var restrictions = template.CollectRestrictions();

        using (Assert.EnterMultipleScope())
        {
            Assert.That(restrictions.ProviderConfidence, Is.EqualTo(ConfidenceLevel.HIGH));
            Assert.That(restrictions.DataSecurity, Is.EqualTo(DataSourceSecurity.SELF_HOSTED));
            Assert.That(restrictions.OutboundData, Is.EqualTo(FROM_MAILBOX.OutboundData));
        }
    }

    [Test]
    public void AnEditedTemplateKeepsWhatItsMessagesCarry()
    {
        // The dialog edits copies of the messages:
        var copy = TemplateFromMailboxChat().ExampleConversation[0].DeepClone();

        Assert.That(copy.OriginRestrictions, Is.SameAs(FROM_MAILBOX));
    }

    [Test]
    public void ATemplateWithMessagesOfAChatWithInternalContentCanBeExported()
    {
        var template = TemplateFromMailboxChat();

        using (Assert.EnterMultipleScope())
        {
            Assert.That(template.CanBeExported(out var earlyIssue), Is.True, earlyIssue);
            Assert.That(template.TryExportAsConfigurationSection(out var luaCode, out var issue), Is.True, issue);
            Assert.That(luaCode, Does.Contain(FIRST_MESSAGE));
            Assert.That(luaCode, Does.Not.Contain(MAILBOX_ID), "What the chat demanded stays behind, which the export asks about first.");
        }
    }

    [Test]
    public void TheSettingsKeepWhatTheMessagesCarry()
    {
        var written = TemplateFromMailboxChat();
        written.ExampleConversation[0].OriginRestrictions = FROM_MAILBOX.WithWebAddressesWrittenByModelIn("The minutes are on https://example.org/minutes.");

        var json = JsonSerializer.Serialize(written, SettingsManager.JSON_OPTIONS);
        var read = JsonSerializer.Deserialize<ChatTemplate>(json, SettingsManager.JSON_OPTIONS)!.CollectRestrictions();

        using (Assert.EnterMultipleScope())
        {
            Assert.That(read.ProviderConfidence, Is.EqualTo(ConfidenceLevel.HIGH));
            Assert.That(read.DataSecurity, Is.EqualTo(DataSourceSecurity.SELF_HOSTED));
            Assert.That(read.OutboundData, Is.EqualTo(FROM_MAILBOX.OutboundData));
            Assert.That(read.WebAddressesWrittenByModels, Is.EquivalentTo(written.ExampleConversation[0].OriginRestrictions!.WebAddressesWrittenByModels));
        }
    }

    [Test]
    public void AMessageWhichCarriesNothingIsStoredAsBefore()
    {
        var stored = JsonNode.Parse(JsonSerializer.Serialize(HandWrittenTemplate(), SettingsManager.JSON_OPTIONS))!.AsObject();
        var message = stored[nameof(ChatTemplate.ExampleConversation)]![0]!.AsObject();

        Assert.That(message.ContainsKey(nameof(ContentBlock.OriginRestrictions)), Is.False);
    }

    [Test]
    public void ATemplateStoredBeforeDemandsNothing()
    {
        var read = JsonSerializer.Deserialize<ChatTemplate>(JsonSerializer.Serialize(HandWrittenTemplate(), SettingsManager.JSON_OPTIONS), SettingsManager.JSON_OPTIONS)!;

        using (Assert.EnterMultipleScope())
        {
            Assert.That(read.ExampleConversation, Has.Count.EqualTo(2), "The template has to hold messages, or this test checks nothing.");
            Assert.That(read.CollectRestrictions().DemandsAnything, Is.False);
        }
    }

    private static void AssertDemandsAsFromMailbox(ChatThread chat)
    {
        using (Assert.EnterMultipleScope())
        {
            Assert.That(chat.RequiredProviderConfidence, Is.EqualTo(ConfidenceLevel.HIGH));
            Assert.That(chat.DataSecurity, Is.EqualTo(DataSourceSecurity.SELF_HOSTED));
            Assert.That(chat.RequiredOutboundDataRestriction, Is.EqualTo(FROM_MAILBOX.OutboundData));
        }
    }

    private static ChatTemplate TemplateFromMailboxChat()
    {
        var template = HandWrittenTemplate();
        foreach (var message in template.ExampleConversation)
            message.OriginRestrictions = FROM_MAILBOX;

        return template;
    }

    private static ChatTemplate HandWrittenTemplate() => new()
    {
        Num = 1,
        Id = "44444444-4444-4444-4444-444444444444",
        Name = "Board minutes",
        SystemPrompt = "You are an assistant of the board.",
        PredefinedUserPrompt = string.Empty,
        ExampleConversation =
        [
            Message(ChatRole.USER, FIRST_MESSAGE),
            Message(ChatRole.AI, "The board decided to move the office."),
        ],
        FileAttachments = [],
        AllowProfileUsage = true,
    };

    private static ContentBlock Message(ChatRole role, string text) => new()
    {
        ContentType = ContentType.TEXT,
        Role = role,
        Content = new ContentText { Text = text },
    };
}