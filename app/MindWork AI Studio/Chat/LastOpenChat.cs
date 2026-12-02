namespace AIStudio.Chat;

/// <summary>
/// The chat which was open when the chat page was left.
/// </summary>
/// <param name="Thread">The thread of the chat, or <c>null</c> for a new chat which had none yet.</param>
/// <param name="WasStored">Whether the chat was saved on the disk at that time.</param>
/// <param name="HasUnsavedChanges">Whether the chat had changes which were not saved.</param>
public sealed record LastOpenChat(ChatThread? Thread, bool WasStored, bool HasUnsavedChanges);