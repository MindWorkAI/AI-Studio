namespace AIStudio.Tools;

/// <summary>
/// What came of loading a stored chat.
/// </summary>
public enum ChatLoadStatus
{
    /// <summary>
    /// There is no such chat, e.g., because it was deleted meanwhile or never stored.
    /// </summary>
    NOT_FOUND = 0,

    /// <summary>
    /// The chat was loaded.
    /// </summary>
    LOADED,

    /// <summary>
    /// Another operation holds the chat, so it is there, but nobody looked into it.
    /// </summary>
    BUSY,

    /// <summary>
    /// The chat is there, but this version of AI Studio cannot read it: its file is damaged, or a newer version stored it.
    /// </summary>
    UNREADABLE,
}