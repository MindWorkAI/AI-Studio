using AIStudio.Chat;
using AIStudio.Tools.AssistantSessions;

namespace AIStudio.Tools.ToolCallingSystem;

/// <summary>
/// The notifications which tell the user that a tool call waits for confirmation where they do not look.
/// </summary>
/// <remarks>
/// A chat runs on as a job and an assistant as a session when the user leaves them, so a confirmation may
/// wait where nobody looks. AIJobService and AssistantSessionService tell the user the same way: with a
/// warning which stays until the user closes it or nothing waits anymore, one per chat or assistant. Its key
/// lets the service hide it again, see MessageBus.HideNotification. Each service brings its own text, since
/// each names what waits.
/// </remarks>
public static class ToolApprovalNotifications
{
    /// <summary>
    /// How much of the title of a chat or an assistant a notification quotes.
    /// </summary>
    /// <remarks>
    /// The title of a chat is its first message unless the user renamed it, so it may be long.
    /// </remarks>
    private const int MAX_TITLE_CHARACTERS = 50;

    /// <summary>
    /// The key of the notification that a chat waits for a confirmation.
    /// </summary>
    /// <param name="chatId">The chat.</param>
    public static string ForChat(Guid chatId) => $"tool-approval-chat-{chatId}";

    /// <summary>
    /// The key of the notification that an assistant waits for a confirmation.
    /// </summary>
    /// <param name="key">The session of the assistant.</param>
    public static string ForAssistant(AssistantSessionKey key) => $"tool-approval-assistant-{key}";

    /// <summary>
    /// Tells the user that a chat or an assistant which is out of sight waits for a confirmation.
    /// </summary>
    /// <param name="messageBus">The message bus which shows the notification.</param>
    /// <param name="key">The key of the notification, see ForChat and ForAssistant.</param>
    /// <param name="messageFormat">The localized text, with {0} for the title.</param>
    /// <param name="title">The title of the chat or the assistant, which the notification shortens.</param>
    public static Task ShowAsync(MessageBus messageBus, string key, string messageFormat, string title) => messageBus.SendWarning(new(AppIcons.TOOL_CALL_AWAITS_CONFIRMATION, string.Format(messageFormat, title.Shorten(MAX_TITLE_CHARACTERS)), StaysUntilClosed: true, Key: key));
}