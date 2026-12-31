using AIStudio.Chat;
using AIStudio.Tools.ToolCallingSystem;

namespace AIStudio.Tools.Services.MailboxChanges;

/// <summary>
/// Finds the changes which tool calls made in mailboxes.
/// </summary>
public static class MailboxChangeExtensions
{
    /// <param name="invocations">The tool calls of an answer.</param>
    extension(IEnumerable<ToolInvocationTrace> invocations)
    {
        /// <summary>
        /// The ids of the changes the calls made in mailboxes.
        /// </summary>
        public IReadOnlyList<Guid> CollectMailboxChangeIds() => invocations.SelectMany(invocation => invocation.MailboxChangeIds).ToList();
    }

    /// <param name="chatThread">The chat.</param>
    extension(ChatThread chatThread)
    {
        /// <summary>
        /// The ids of the changes in mailboxes which the user finds below the answers of the chat.
        /// </summary>
        public IReadOnlyList<Guid> CollectShownMailboxChangeIds() => chatThread.Blocks
            .Where(block => block is { HideFromUser: false, Role: ChatRole.AI })
            .Select(block => block.Content)
            .OfType<ContentText>()
            .SelectMany(content => content.ToolInvocations.CollectMailboxChangeIds())
            .ToList();
    }
}