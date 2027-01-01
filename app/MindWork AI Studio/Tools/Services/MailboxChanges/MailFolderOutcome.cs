namespace AIStudio.Tools.Services.MailboxChanges;

/// <summary>
/// What came of creating or renaming a folder.
/// </summary>
/// <param name="Status">How it ended. Only with MailboxChangeStatus.DONE, the folder is there under its new name.</param>
/// <param name="FolderPath">The full path of the folder as the server names it now, or null unless the folder is there under its new name.</param>
/// <param name="IsIndexBehind">Whether the index learns about the folder only from the next sync.</param>
/// <param name="IsSyncRequested">Whether a sync is on its way. Without one, e.g., since the updates of the mailbox are paused, the index stays behind for longer.</param>
/// <param name="LostEarlierChanges">Whether the journal still knows the folder by its old name, so that earlier changes of its mails can no longer be undone.</param>
public sealed record MailFolderOutcome(MailboxChangeStatus Status, string? FolderPath = null, bool IsIndexBehind = false, bool IsSyncRequested = false, bool LostEarlierChanges = false);