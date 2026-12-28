using AIStudio.Chat;

namespace AIStudio.Tools;

/// <summary>
/// A stored chat, or the reason why it could not be loaded.
/// </summary>
/// <param name="Status">What came of loading the chat.</param>
/// <param name="Chat">The chat, or null unless it was loaded.</param>
/// <param name="Exception">What kept the chat from being read, or null when it was read or its file simply holds no chat.</param>
public readonly record struct ChatLoadResult(ChatLoadStatus Status, ChatThread? Chat = null, Exception? Exception = null);