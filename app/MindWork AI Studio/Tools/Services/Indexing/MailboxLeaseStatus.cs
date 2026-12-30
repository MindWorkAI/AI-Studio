namespace AIStudio.Tools.Services.Indexing;

/// <summary>
/// What came of borrowing the connection of a mailbox, cf. DataSourceEmbeddingService.UseMailboxConnectionAsync.
/// </summary>
public enum MailboxLeaseStatus
{
    /// <summary>
    /// The work is done.
    /// </summary>
    DONE,

    /// <summary>
    /// A sync, or somebody else, used the connection for longer than the caller wanted to wait. Nothing was sent to the server.
    /// </summary>
    BUSY,

    /// <summary>
    /// The mailbox is not configured, or was deleted meanwhile, or the index cannot be reached, which knows whether a sign-in was refused.
    /// </summary>
    NOT_AVAILABLE,

    /// <summary>
    /// The organization allows only its own mail servers, and the server of the mailbox is none of them. Nothing was sent to the server.
    /// </summary>
    SERVER_NOT_ALLOWED,

    /// <summary>
    /// The server refused to sign in, just now or some time ago. Nobody tries again until the user dealt with it.
    /// </summary>
    SIGN_IN_REFUSED,

    /// <summary>
    /// The password could not be read from the OS keyring. Nothing was sent to the server.
    /// </summary>
    PASSWORD_UNREADABLE,

    /// <summary>
    /// No connection came about, or it broke while the caller worked with it, cf. MailboxLeaseResult.Failure.
    /// </summary>
    CONNECTION_FAILED,

    /// <summary>
    /// The caller worked with the connection for too long, so it was closed.
    /// </summary>
    TIMED_OUT,
}