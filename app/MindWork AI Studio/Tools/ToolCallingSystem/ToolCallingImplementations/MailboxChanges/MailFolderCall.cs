using AIStudio.Settings.DataModel;

namespace AIStudio.Tools.ToolCallingSystem.ToolCallingImplementations.MailboxChanges;

/// <summary>
/// A call of Create Mail Folder or Rename Mail Folder, as the model made it.
/// </summary>
/// <param name="Mailbox">The mailbox.</param>
/// <param name="FolderPath">The full path of the folder to rename, or of the one to create another one in, as the model wrote it. Null creates the folder in the root folder of the mailbox.</param>
/// <param name="Name">The new name of the folder, or the name of the new one.</param>
/// <param name="IsRenaming">Whether the folder exists already.</param>
internal sealed record MailFolderCall(DataSourceMailbox Mailbox, string? FolderPath, string Name, bool IsRenaming);