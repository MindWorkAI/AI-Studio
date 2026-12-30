using AIStudio.Tools.Services.Indexing;

namespace AIStudio.Tools.Mail;

/// <summary>
/// What came of reading a mail of the index from its server.
/// </summary>
/// <param name="Outcome">Whether the mail was found.</param>
/// <param name="LeaseStatus">Whether the server could be reached and, when not, why.</param>
/// <param name="Failure">Why the connection failed. Only there with MailboxLeaseStatus.CONNECTION_FAILED.</param>
/// <param name="Value">What was read. Only there with MailSearchOutcome.FOUND.</param>
/// <typeparam name="T">What was read.</typeparam>
public sealed record MailServerResult<T>(MailSearchOutcome Outcome, MailboxLeaseStatus LeaseStatus = MailboxLeaseStatus.DONE, MailboxConnectionFailure? Failure = null, T? Value = null) where T : class;