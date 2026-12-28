using AIStudio.Chat;

namespace AIStudio.Tools;

/// <summary>
/// A stored chat, or the reason why it could not be loaded.
/// </summary>
/// <param name="Status">What came of loading the chat.</param>
/// <param name="Chat">The chat, or null unless it was loaded.</param>
public readonly record struct ChatLoadResult(ChatLoadStatus Status, ChatThread? Chat = null);