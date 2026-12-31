namespace AIStudio.Tools.Mail;

/// <summary>
/// A folder which was opened to change its mails, and what its server lets AI Studio change there.
/// </summary>
/// <remarks>
/// A server may open a folder of somebody else for reading only, or keep a flag only until the
/// connection ends. Neither is an error for it, so nobody would hear that nothing changed.
/// </remarks>
/// <param name="State">How the folder stands. How many of its mails are unread is the number the server told last, cf. ImapMailboxConnector.OpenFolderAsync.</param>
/// <param name="KeepsSeenFlag">Whether the server keeps it when a mail is marked as read or unread.</param>
/// <param name="KeepsFlaggedFlag">Whether the server keeps it when a mail is flagged or no longer flagged.</param>
/// <param name="CanMoveMails">Whether single mails of the folder can be moved safely, cf. ImapMailboxConnector.MovesMailsSafely.</param>
public sealed record MailFolderForChanges(MailFolderState State, bool KeepsSeenFlag, bool KeepsFlaggedFlag, bool CanMoveMails);