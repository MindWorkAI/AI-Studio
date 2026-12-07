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
    /// Hands over the chat which was open when the chat page was left last, and forgets it.
    /// </summary>
    /// <remarks>
    /// Only the first chat component of a page gets it this way. The page creates its chat component
    /// anew, e.g., whenever the workspace sidebar is shown or hidden, and keeps its chat for the next
    /// one. That one finds nothing here: it starts while the page renders, before the component it
    /// replaces goes away and remembers its chat, which happens only after the render.
    /// </remarks>
    /// <returns>The chat which was open, or <c>null</c> when it was handed over already or the page was never left.</returns>
    public LastOpenChat? Take()
    {
        lock (this.syncRoot)
        {
            var chat = this.lastOpenChat;
            this.lastOpenChat = null;
            return chat;
        }
    }
}