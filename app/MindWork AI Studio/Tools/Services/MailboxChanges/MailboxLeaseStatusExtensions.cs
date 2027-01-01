using AIStudio.Tools.Services.Indexing;

namespace AIStudio.Tools.Services.MailboxChanges;

/// <summary>
/// Reads what came of borrowing the connection of a mailbox as the end of a change.
/// </summary>
internal static class MailboxLeaseStatusExtensions
{
    /// <param name="status">What came of borrowing the connection.</param>
    extension(MailboxLeaseStatus status)
    {
        /// <summary>
        /// How a change ends which did not get the connection, or lost it.
        /// </summary>
        public MailboxChangeStatus ToChangeStatus() => status switch
        {
            MailboxLeaseStatus.BUSY => MailboxChangeStatus.BUSY,
            MailboxLeaseStatus.SERVER_NOT_ALLOWED => MailboxChangeStatus.SERVER_NOT_ALLOWED,
            MailboxLeaseStatus.SIGN_IN_REFUSED => MailboxChangeStatus.SIGN_IN_REFUSED,
            MailboxLeaseStatus.PASSWORD_UNREADABLE => MailboxChangeStatus.PASSWORD_UNREADABLE,
            MailboxLeaseStatus.CONNECTION_FAILED or MailboxLeaseStatus.TIMED_OUT => MailboxChangeStatus.CONNECTION_FAILED,

            _ => MailboxChangeStatus.NOT_AVAILABLE,
        };
    }
}