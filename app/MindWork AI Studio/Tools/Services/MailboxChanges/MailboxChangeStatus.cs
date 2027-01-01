namespace AIStudio.Tools.Services.MailboxChanges;

/// <summary>
/// How a change in a mailbox ended. Whatever the reason, the mails which changed until then stay changed.
/// </summary>
public enum MailboxChangeStatus
{
    /// <summary>
    /// It was the turn of every mail, cf. MailChangeResult.
    /// </summary>
    DONE,

    /// <summary>
    /// The user stopped it.
    /// </summary>
    STOPPED,

    /// <summary>
    /// A sync, a backup, or somebody else needed the mailbox for too long.
    /// </summary>
    BUSY,

    /// <summary>
    /// The mailbox is not configured, or the index cannot be reached.
    /// </summary>
    NOT_AVAILABLE,

    /// <summary>
    /// The change could not be noted, so nobody would be able to undo it. Nothing changed.
    /// </summary>
    NOT_UNDOABLE,

    /// <summary>
    /// The organization does not allow the server of the mailbox.
    /// </summary>
    SERVER_NOT_ALLOWED,

    /// <summary>
    /// The server refused to sign in.
    /// </summary>
    SIGN_IN_REFUSED,

    /// <summary>
    /// The password could not be read from the OS keyring.
    /// </summary>
    PASSWORD_UNREADABLE,

    /// <summary>
    /// No connection came about, or it broke more than once.
    /// </summary>
    CONNECTION_FAILED,

    /// <summary>
    /// The server cannot move single mails safely, cf. ImapMailboxConnector.MovesMailsSafely. Nothing moved.
    /// </summary>
    MOVING_NOT_SUPPORTED,

    /// <summary>
    /// Mails cannot be moved into the given folder: it is gone, unknown to the index, or none for the user to sort mails into.
    /// </summary>
    TARGET_NOT_AVAILABLE,

    /// <summary>
    /// The user has to choose the folder for deleted mails first, cf. MailDeletionFolder.NeedsChoice. Nothing was deleted.
    /// </summary>
    DELETION_FOLDER_NOT_CHOSEN,

    /// <summary>
    /// The folder for deleted mails is gone. Unless it went while mails moved there, nothing was deleted.
    /// </summary>
    DELETION_FOLDER_MISSING,

    /// <summary>
    /// The chosen folder cannot take the deleted mails, cf. MailDeletionFolder.IsSuitable. Nothing was deleted.
    /// </summary>
    DELETION_FOLDER_UNSUITABLE,

    /// <summary>
    /// The server answered a command with an error, e.g., since the mailbox is full.
    /// </summary>
    SERVER_REFUSED,
}