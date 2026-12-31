namespace AIStudio.Tools.Services.MailboxChanges;

/// <summary>
/// What became of a mail which was supposed to change.
/// </summary>
/// <remarks>
/// A mail may lie in several folders and turn out differently in each. The value which comes last here counts then.
/// </remarks>
public enum MailChangeResult
{
    /// <summary>
    /// The change was stopped, or broke off, before it was the turn of the mail.
    /// </summary>
    NOT_REACHED,

    /// <summary>
    /// The mail was already as it was supposed to be.
    /// </summary>
    ALREADY_DONE,

    /// <summary>
    /// The mail lies only outside the root folder of the mailbox, e.g., among the sent mails. AI Studio reads it there, but never changes it.
    /// </summary>
    OUTSIDE_ROOT,

    /// <summary>
    /// The mail no longer lies where the index knows it, so somebody moved or deleted it.
    /// </summary>
    NOT_FOUND,

    /// <summary>
    /// A folder is missing in which the mail was supposed to change, or into which it was supposed to go.
    /// </summary>
    FOLDER_MISSING,

    /// <summary>
    /// The server numbered the folder of the mail anew, so nobody can tell which mail is which before the next sync.
    /// </summary>
    INDEX_OUTDATED,

    /// <summary>
    /// The server lets nobody change this in the folder of the mail.
    /// </summary>
    FOLDER_READ_ONLY,

    /// <summary>
    /// The server was asked to change the mail, but left it as it was.
    /// </summary>
    REFUSED,

    /// <summary>
    /// The server copied the mail into the other folder, but did not take it out of the old one, so it lies in both.
    /// </summary>
    COPIED_ONLY,

    /// <summary>
    /// The connection broke while the server was changing the mail, and nobody could look afterward what became of it.
    /// </summary>
    UNCERTAIN,

    /// <summary>
    /// The mail changed.
    /// </summary>
    CHANGED,
}