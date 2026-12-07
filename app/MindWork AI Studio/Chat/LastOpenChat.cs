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
    /// Decides how the chat page shows this chat again.
    /// </summary>
    /// <remarks>
    /// A saved chat without unsaved changes is read from the disk again, so that it shows what happened
    /// to it meanwhile, e.g., an answer which was finished in the background. A chat which was saved but
    /// is gone by now was deleted, and the page starts with a new chat. Any other chat comes back from
    /// memory, with its unsaved changes, so that the user is still asked before they are lost.
    /// </remarks>
    /// <param name="isStoredNow">Whether the chat is on the disk now.</param>
    /// <returns>How the chat page shows this chat again.</returns>
    public LastOpenChatRestore ChooseRestore(bool isStoredNow)
    {
        if (this.Thread is null)
            return LastOpenChatRestore.START_NEW_CHAT;

        if (isStoredNow && !this.HasUnsavedChanges)
            return LastOpenChatRestore.LOAD_FROM_DISK;

        if (!isStoredNow && this.WasStored)
            return LastOpenChatRestore.START_NEW_CHAT;

        return LastOpenChatRestore.TAKE_FROM_MEMORY;
    }
}