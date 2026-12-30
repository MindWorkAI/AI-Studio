using AIStudio.Tools.PluginSystem;
using AIStudio.Tools.Services.Indexing;

namespace AIStudio.Tools.Mail;

public static class MailServerResultExtensions
{
    private static string TB(string fallbackEN) => I18N.I.T(fallbackEN, typeof(MailServerResultExtensions).Namespace, nameof(MailServerResultExtensions));

    private static string TA(string fallbackEN) => I18N.I.TA(fallbackEN, typeof(MailServerResultExtensions).Namespace, nameof(MailServerResultExtensions));

    /// <typeparam name="T">What should have been read.</typeparam>
    /// <param name="result">What came of asking the server.</param>
    extension<T>(MailServerResult<T> result) where T : class
    {
        /// <summary>
        /// Why nothing came from the server, for the user. Empty when something did.
        /// </summary>
        public string Explanation => result switch
        {
            { Outcome: MailSearchOutcome.FOUND } => string.Empty,
            { Outcome: MailSearchOutcome.NOT_FOUND } => TB("AI Studio cannot find the mail on the server anymore. Presumably, somebody deleted it or moved it into a folder which AI Studio does not sync, or it is older than the period of the mailbox."),
            { Outcome: MailSearchOutcome.NOT_FOUND_WITHOUT_SYNC } => TB("The mail is no longer where the last sync found it. AI Studio cannot look for it in the other folders right now, for example, because the updates of the mailbox are paused."),
            { LeaseStatus: MailboxLeaseStatus.SERVER_NOT_ALLOWED } => MailboxConnectionFailure.SERVER_NOT_ALLOWED.Description,
            { LeaseStatus: MailboxLeaseStatus.SIGN_IN_REFUSED } => TA("The mail server refused to sign you in. Presumably your password changed. AI Studio does not try again on its own, so that your account is not locked. Please enter your current password in the settings of the mailbox."),
            { LeaseStatus: MailboxLeaseStatus.PASSWORD_UNREADABLE } => TA("The password of the mailbox could not be read from the operating system. Please enter it again in the settings of the mailbox."),
            { LeaseStatus: MailboxLeaseStatus.CONNECTION_FAILED, Failure: { } failure } => failure.Description,
            { LeaseStatus: MailboxLeaseStatus.TIMED_OUT } => TB("The mail server took too long to answer."),

            _ => TB("AI Studio cannot reach the mailbox right now."),
        };

        /// <summary>
        /// Whether it may work when the user simply tries again, without changing anything first.
        /// </summary>
        public bool MayWorkLater => result is { Outcome: MailSearchOutcome.NOT_SEARCHED, LeaseStatus: not (MailboxLeaseStatus.SERVER_NOT_ALLOWED or MailboxLeaseStatus.SIGN_IN_REFUSED or MailboxLeaseStatus.PASSWORD_UNREADABLE) };
    }
}