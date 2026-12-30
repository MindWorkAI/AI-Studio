using AIStudio.Tools.Mail;

namespace AIStudio.Tools.Services.Indexing;

/// <summary>
/// What came of borrowing the connection of a mailbox.
/// </summary>
/// <param name="Status">Whether the work is done and, when not, why.</param>
/// <param name="Value">What the work returned. Only there with MailboxLeaseStatus.DONE.</param>
/// <param name="Failure">Why the connection failed. Only there with MailboxLeaseStatus.CONNECTION_FAILED.</param>
/// <typeparam name="T">What the work returns.</typeparam>
public sealed record MailboxLeaseResult<T>(MailboxLeaseStatus Status, T? Value = default, MailboxConnectionFailure? Failure = null);