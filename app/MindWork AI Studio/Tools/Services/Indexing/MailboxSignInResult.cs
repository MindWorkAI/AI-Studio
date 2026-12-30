using AIStudio.Tools.Databases.IndexStore;
using AIStudio.Tools.Mail;

namespace AIStudio.Tools.Services.Indexing;

/// <summary>
/// What came of signing in to a mailbox, cf. MailboxSignIn.
/// </summary>
/// <param name="Connector">The connection, signed in, which belongs to the caller. Null when there is none.</param>
/// <param name="Failure">Why there is no connection. Null when there is one, and when the password could not be read, so that nothing was tried.</param>
/// <param name="AuthFailure">The sign-in the server refused, just now or some time ago. In the latter case, nothing was tried.</param>
internal sealed record MailboxSignInResult(ImapMailboxConnector? Connector, MailboxConnectionFailure? Failure, MailboxAuthFailure? AuthFailure)
{
    /// <summary>
    /// The password could not be read from the OS keyring.
    /// </summary>
    public static readonly MailboxSignInResult PASSWORD_UNREADABLE = new(null, null, null);

    public static MailboxSignInResult SignedIn(ImapMailboxConnector connector) => new(connector, null, null);

    public static MailboxSignInResult Refused(MailboxAuthFailure authFailure) => new(null, MailboxConnectionFailure.AUTHENTICATION_FAILED, authFailure);

    public static MailboxSignInResult Failed(MailboxConnectionFailure failure) => new(null, failure, null);
}