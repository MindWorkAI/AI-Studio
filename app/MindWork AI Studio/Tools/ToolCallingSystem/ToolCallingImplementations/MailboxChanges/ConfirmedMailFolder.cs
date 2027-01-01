namespace AIStudio.Tools.ToolCallingSystem.ToolCallingImplementations.MailboxChanges;

/// <summary>
/// The folder which the confirmation named: the one to rename, or the one in which to create another one.
/// </summary>
/// <remarks>
/// By the time the call runs, the path which the model wrote may fit another folder, e.g., one whose name differs in the
/// case only.
/// </remarks>
/// <param name="MailboxId">The id of its mailbox.</param>
/// <param name="FolderPath">The full path of the folder, or empty for the top level of the mailbox.</param>
internal sealed record ConfirmedMailFolder(string MailboxId, string FolderPath) : IToolCallScope;