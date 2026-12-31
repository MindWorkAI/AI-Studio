namespace AIStudio.Tools.ToolCallingSystem.ToolCallingImplementations.Mailboxes;

/// <summary>
/// What a mail tool does about something which may have changed in a mailbox since its last sync.
/// </summary>
public enum MailSyncDecision
{
    /// <summary>
    /// Nothing: the tool does not depend on the latest changes, the last sync is recent, or the mailbox waits for the user to sign in again or to resume its updates.
    /// </summary>
    NOT_NEEDED,

    /// <summary>
    /// A sync of the mailbox is due, and the tool requests it. The result says what may be outdated until it is done.
    /// </summary>
    SYNC_REQUESTED,

    /// <summary>
    /// A sync would be due, but the user switched off that the data sources refresh on their own. The result says how to sync by hand.
    /// </summary>
    AUTOMATIC_REFRESH_OFF,
}