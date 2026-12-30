namespace AIStudio.Tools.Mail;

/// <summary>
/// Whether a mail of the index was found on its server.
/// </summary>
public enum MailSearchOutcome
{
    /// <summary>
    /// Nobody could look, cf. MailServerResult.LeaseStatus.
    /// </summary>
    NOT_SEARCHED,

    FOUND,

    /// <summary>
    /// The mail is at none of the places the index knows, not even after a sync. Most likely, it was
    /// deleted, or moved into a folder which AI Studio does not sync.
    /// </summary>
    NOT_FOUND,

    /// <summary>
    /// The mail is at none of the places the index knows, and AI Studio may not sync the mailbox right
    /// now to look for it elsewhere.
    /// </summary>
    NOT_FOUND_WITHOUT_SYNC,
}