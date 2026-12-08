namespace AIStudio.Settings.DataModel;

/// <summary>
/// What the chat page shows when the user returns to it without asking for a particular chat.
/// </summary>
public enum ChatPageReturnBehavior
{
    /// <summary>
    /// A new chat, as before AI Studio could reopen the last one.
    /// </summary>
    START_NEW_CHAT,

    /// <summary>
    /// The chat which was open when the user left the page, until AI Studio closes.
    /// </summary>
    REOPEN_LAST_CHAT,

    /// <summary>
    /// The chat which was open when the user left the page, and after a restart the saved chat which was open last.
    /// </summary>
    REOPEN_LAST_CHAT_AFTER_RESTART,
}