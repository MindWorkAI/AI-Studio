namespace AIStudio.Tools.Databases.ProvenanceStore;

/// <summary>
/// What became of a mail which AI Studio was about to change.
/// </summary>
/// <remarks>
/// Stored by name, so a value keeps its name once it was released.
/// </remarks>
public enum MailChangeState
{
    /// <summary>
    /// The change was about to be sent to the server, or was just sent. Nobody knows yet whether the server carried it out.
    /// </summary>
    PENDING,

    /// <summary>
    /// The server changed the mail.
    /// </summary>
    CHANGED,

    /// <summary>
    /// The server left the mail as it was.
    /// </summary>
    NOT_CHANGED,

    /// <summary>
    /// The mail is neither where it was nor where it was supposed to go, so somebody else moved or deleted it at the same time.
    /// </summary>
    NOT_FOUND,

    /// <summary>
    /// The server changed the mail, and changed it back since.
    /// </summary>
    UNDONE,
}