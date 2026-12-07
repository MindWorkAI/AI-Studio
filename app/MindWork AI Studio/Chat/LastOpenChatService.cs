using AIStudio.Settings;
using AIStudio.Settings.DataModel;

namespace AIStudio.Chat;

/// <summary>
/// Remembers which chat was open when the chat page was left, so that returning to the page can
/// show it again, see DataChat.ReturnBehavior.
/// </summary>
/// <remarks>
/// Kept in memory, until AI Studio closes. A chat which was never saved, e.g., while chats are stored
/// manually or workspaces are disabled, survives the page this way, too. A saved chat is read from the
/// disk again when it comes back, so that it shows what happened to it meanwhile. Only the location of
/// a chat outlasts a restart, in the settings, and only when the user wants it to, see NoteOpenChat.
/// </remarks>
/// <param name="settingsManager">Holds the location of the chat which was open last.</param>
public sealed class LastOpenChatService(SettingsManager settingsManager)
{
    private readonly Lock syncRoot = new();
    private LastOpenChat? lastOpenChat;

    /// <summary>
    /// Whether the chat stored in the settings may still come back, which only the first chat page after the start may show.
    /// </summary>
    private bool mayOfferStoredChat = true;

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
    /// replaces goes away and remembers its chat, which happens only after the render.<br/><br/>
    ///
    /// Before the chat page was left for the first time, the saved chat which was open last before
    /// AI Studio closed comes back instead, once, if the user wants it to.
    /// </remarks>
    /// <returns>The chat which was open, or <c>null</c> when it was handed over already or there is none.</returns>
    public LastOpenChat? Take()
    {
        lock (this.syncRoot)
        {
            var chat = this.lastOpenChat ?? this.StoredChat();
            this.lastOpenChat = null;
            this.mayOfferStoredChat = false;
            return chat;
        }
    }

    /// <summary>
    /// Notes which chat is open on the chat page, so that it comes back after a restart.
    /// </summary>
    /// <remarks>
    /// The chat component calls this after every render, so that the location is up to date also when
    /// AI Studio closes while the chat page is open. The settings are stored only when it changed, and
    /// away from the renderer, since storing serializes all of them.
    /// </remarks>
    /// <param name="chat">The open chat, or <c>null</c> for a new chat without a thread.</param>
    public void NoteOpenChat(ChatThread? chat)
    {
        if (this.KeepLocationOf(chat))
            Task.Run(settingsManager.StoreSettings).Observe($"{nameof(LastOpenChatService)}: storing the location of the open chat");
    }

    /// <summary>
    /// Keeps the location of the open chat in the settings, while the user wants it to come back after a restart, and drops it otherwise.
    /// </summary>
    /// <remarks>
    /// A store which runs on another thread meanwhile may read the location while it changes. At worst,
    /// the chat page shows a new chat after the next start, since a location without a chat is ignored.
    /// </remarks>
    /// <param name="chat">The open chat, or <c>null</c> for a new chat without a thread.</param>
    /// <returns>Whether the settings changed, so that they have to be stored.</returns>
    internal bool KeepLocationOf(ChatThread? chat)
    {
        var chatSettings = settingsManager.ConfigurationData.Chat;
        LoadChat? location = chat is not null && chatSettings.ReturnBehavior.ReopensLastChatAfterRestart ? new LoadChat(chat.WorkspaceId, chat.ChatId) : null;
        if (location == chatSettings.LastOpenChatLocation)
            return false;

        chatSettings.LastOpenChatLocation = location;
        return true;
    }

    /// <summary>
    /// Gives the saved chat which was open last before AI Studio closed, while it may still come back.
    /// </summary>
    private LastOpenChat? StoredChat()
    {
        var chatSettings = settingsManager.ConfigurationData.Chat;
        if (!this.mayOfferStoredChat || !chatSettings.ReturnBehavior.ReopensLastChatAfterRestart || chatSettings.LastOpenChatLocation is not { } location)
            return null;

        return LastOpenChat.OfStoredChat(location);
    }
}