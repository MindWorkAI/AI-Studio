namespace AIStudio.Chat;

/// <summary>
/// Remembers which chat was open when the chat page was left, so that returning to the page can
/// show it again, see DataChat.ReturnBehavior.
/// </summary>
/// <remarks>
/// Kept in memory only, until AI Studio closes. A chat which was never saved, e.g., while chats are
/// stored manually or workspaces are disabled, survives the page this way, too. A saved chat is read
/// from the disk again when it comes back, so that it shows what happened to it meanwhile.
/// </remarks>
public sealed class LastOpenChatService
{
    private readonly Lock syncRoot = new();
    private LastOpenChat? lastOpenChat;

    /// <summary>
    /// Remembers the chat which is open while the chat page goes away.
    /// </summary>
    /// <param name="chat">What was open; a new chat without a thread is remembered as such.</param>
    public void Remember(LastOpenChat chat)
    {
        lock (this.syncRoot)
            this.lastOpenChat = chat;
    }

    /// <summary>
    /// The chat which was open when the chat page was left last, or <c>null</c> when the page was never left.
    /// </summary>
    public LastOpenChat? Recall()
    {
        lock (this.syncRoot)
            return this.lastOpenChat;
    }
}

/// <summary>
/// The chat which was open when the chat page was left.
/// </summary>
/// <param name="Thread">The thread of the chat, or <c>null</c> for a new chat which had none yet.</param>
/// <param name="WasStored">Whether the chat was saved on the disk at that time.</param>
/// <param name="HasUnsavedChanges">Whether the chat had changes which were not saved.</param>
public sealed record LastOpenChat(ChatThread? Thread, bool WasStored, bool HasUnsavedChanges);