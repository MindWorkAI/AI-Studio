using AIStudio.Settings;
using AIStudio.Settings.DataModel;

using Microsoft.Extensions.Logging.Abstractions;

namespace AIStudio.Tests.Settings;

/// <summary>
/// Checks what the chat page shows when the user returns to it, for each choice of the option "When returning to the chat page".
/// </summary>
[TestFixture]
public sealed class ChatPageReturnBehaviorTests
{
    [TestCase(ChatPageReturnBehavior.START_NEW_CHAT, false, false)]
    [TestCase(ChatPageReturnBehavior.REOPEN_LAST_CHAT, true, false)]
    [TestCase(ChatPageReturnBehavior.REOPEN_LAST_CHAT_AFTER_RESTART, true, true)]
    public void EachChoiceReopensTheLastChatAsItsNameSays(ChatPageReturnBehavior behavior, bool reopensLastChat, bool reopensLastChatAfterRestart)
    {
        using (Assert.EnterMultipleScope())
        {
            Assert.That(behavior.ReopensLastChat, Is.EqualTo(reopensLastChat));
            Assert.That(behavior.ReopensLastChatAfterRestart, Is.EqualTo(reopensLastChatAfterRestart));
        }
    }

    [Test]
    public void TheLastChatComesBackUntilAIStudioClosesByDefault()
    {
        var settingsManager = new SettingsManager(NullLogger<SettingsManager>.Instance, null!);
        using (Assert.EnterMultipleScope())
        {
            Assert.That(settingsManager.ConfigurationData.Chat.ReturnBehavior, Is.EqualTo(ChatPageReturnBehavior.REOPEN_LAST_CHAT));
            Assert.That(settingsManager.ConfigurationData.Chat.LastOpenChatLocation, Is.Null, "Nothing comes back after a restart unless the user wants it to.");
        }
    }
}