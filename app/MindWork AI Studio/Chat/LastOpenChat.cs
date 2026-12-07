namespace AIStudio.Chat;

/// <summary>
/// The chat which was open when the chat page was left.
/// </summary>
/// <param name="Thread">The thread of the chat, or <c>null</c> for a new chat which had none yet.</param>
/// <param name="WasStored">Whether the chat was saved on the disk at that time.</param>
/// <param name="HasUnsavedChanges">Whether the chat had changes which were not saved.</param>
public sealed record LastOpenChat(ChatThread? Thread, bool WasStored, bool HasUnsavedChanges)
{
    /// <summary>
    /// Where the chat is stored, or would be, or <c>null</c> for a new chat without a thread.
    /// </summary>
    /// <remarks>
    /// A chat which comes back after a restart has its location only, see OfStoredChat.
    /// </remarks>
    public LoadChat? Location { get; init; } = Thread is null ? null : new LoadChat(Thread.WorkspaceId, Thread.ChatId);

    /// <summary>
    /// The chat template the user chose for a new chat without a thread.
    /// </summary>
    /// <remarks>
    /// <c>null</c> when the user kept the one preselected for new chats, which may have changed by the
    /// time the user returns, e.g., in the settings; and for a chat with a thread, which keeps its own.
    /// </remarks>
    public string? ChosenChatTemplateId { get; init; }

    /// <summary>
    /// A copy of the message the user started in a new chat without a thread, or <c>null</c> when there is none.
    /// </summary>
    /// <remarks>
    /// Such a chat lives in the composer of the chat page only, which goes away with the page. A chat
    /// with a thread keeps its message in its draft instead.
    /// </remarks>
    public ChatDraft? StartedMessage { get; init; }

    /// <summary>
    /// Remembers a new chat without a thread.
    /// </summary>
    /// <param name="chosenChatTemplateId">The chat template the user chose for it, or <c>null</c> when the user kept the preselected one.</param>
    /// <param name="startedMessage">A copy of the message the user started in it, or <c>null</c> when there is none.</param>
    /// <returns>The new chat as it was left.</returns>
    public static LastOpenChat OfNewChat(string? chosenChatTemplateId, ChatDraft? startedMessage) => new(null, WasStored: false, HasUnsavedChanges: false)
    {
        ChosenChatTemplateId = chosenChatTemplateId,
        StartedMessage = startedMessage,
    };

    /// <summary>
    /// Remembers the saved chat which was open last before AI Studio closed.
    /// </summary>
    /// <param name="location">Where the chat is stored.</param>
    /// <returns>The chat as it was left, which comes back from the disk only.</returns>
    public static LastOpenChat OfStoredChat(LoadChat location) => new(null, WasStored: true, HasUnsavedChanges: false)
    {
        Location = location,
    };

    /// <summary>
    /// Decides how the chat page shows this chat again.
    /// </summary>
    /// <remarks>
    /// A new chat without a thread stays new, with the chat template the user chose and the message the
    /// user started. A saved chat without unsaved changes is read from the disk again, so that it shows
    /// what happened to it meanwhile, e.g., an answer which was finished in the background; so is the
    /// one which comes back after a restart. A chat which was saved but is gone by now was deleted, and
    /// the page starts with a new chat. Any other chat comes back from memory, with its unsaved changes,
    /// so that the user is still asked before they are lost.
    /// </remarks>
    /// <param name="isStoredNow">Whether the chat is on the disk now.</param>
    /// <returns>How the chat page shows this chat again.</returns>
    public LastOpenChatRestore ChooseRestore(bool isStoredNow)
    {
        if (this.Location is null)
            return LastOpenChatRestore.CONTINUE_NEW_CHAT;

        if (isStoredNow && !this.HasUnsavedChanges)
            return LastOpenChatRestore.LOAD_FROM_DISK;

        if (!isStoredNow && this.WasStored)
            return LastOpenChatRestore.START_NEW_CHAT;

        return LastOpenChatRestore.TAKE_FROM_MEMORY;
    }
}