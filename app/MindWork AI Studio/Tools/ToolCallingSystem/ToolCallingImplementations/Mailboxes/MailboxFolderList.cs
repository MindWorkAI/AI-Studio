using AIStudio.Settings.DataModel;
using AIStudio.Tools.Services;

namespace AIStudio.Tools.ToolCallingSystem.ToolCallingImplementations.Mailboxes;

/// <summary>
/// The folders of one mailbox which match what the model looks for.
/// </summary>
/// <param name="Mailbox">The mailbox.</param>
/// <param name="Coverage">What the index knows about it, or null when that cannot be read.</param>
/// <param name="Page">The folders, on the page asked for.</param>
/// <param name="Sync">What was done about folders which may have changed since the last sync.</param>
internal sealed record MailboxFolderList(DataSourceMailbox Mailbox, MailboxCoverage? Coverage, MailFolderPage Page, MailSyncDecision Sync);