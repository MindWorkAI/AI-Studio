using AIStudio.Settings.DataModel;
using AIStudio.Tools.Services;
using AIStudio.Tools.Services.MailboxChanges;

namespace AIStudio.Tools.ToolCallingSystem.ToolCallingImplementations.MailboxChanges;

/// <summary>
/// Which mails of one mailbox a call changes, as the index knows them.
/// </summary>
/// <param name="Mailbox">The mailbox.</param>
/// <param name="Coverage">Its folders, and how far its index reaches.</param>
/// <param name="Request">What to change. It names only mails which are not yet as they are supposed to be, maybe none.</param>
/// <param name="Preview">What the change would do.</param>
/// <param name="FolderIsMissing">Whether the mailbox has none of the folders the model named in the conditions, so that none of its mails was picked.</param>
internal sealed record PreparedMailboxChange(DataSourceMailbox Mailbox, MailboxCoverage Coverage, MailboxChangeRequest Request, MailboxChangePreview Preview, bool FolderIsMissing);