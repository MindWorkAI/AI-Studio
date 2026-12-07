namespace AIStudio.Chat;

/// <summary>
/// How the chat page shows the chat again which was open when the user left it, see LastOpenChat.ChooseRestore.
/// </summary>
public enum LastOpenChatRestore
{
    /// <summary>
    /// The chat page starts with a new chat, since the chat which was open is gone.
    /// </summary>
    START_NEW_CHAT,

    /// <summary>
    /// The new chat without a thread which was open stays new, with its chat template and the message the user started in it.
    /// </summary>
    CONTINUE_NEW_CHAT,

    /// <summary>
    /// The chat is read from the disk again, so that it shows what happened to it meanwhile.
    /// </summary>
    LOAD_FROM_DISK,

    /// <summary>
    /// The chat comes back from memory, with the changes which were not saved.
    /// </summary>
    TAKE_FROM_MEMORY,
}