using AIStudio.Tools.PluginSystem;

namespace AIStudio.Tools.Mail.Trust;

public static class MailTrustIssueExtensions
{
    private static string TB(string fallbackEN) => I18N.I.T(fallbackEN, typeof(MailTrustIssueExtensions).Namespace, nameof(MailTrustIssueExtensions));

    private static string TA(string fallbackEN) => I18N.I.TA(fallbackEN, typeof(MailTrustIssueExtensions).Namespace, nameof(MailTrustIssueExtensions));

    extension(MailTrustIssue issue)
    {
        /// <summary>
        /// What the user reads when no model rated a mail, or empty when one did.
        /// </summary>
        public string Explanation => issue switch
        {
            MailTrustIssue.NONE => string.Empty,
            MailTrustIssue.INDEX_NOT_AVAILABLE => TB("At the moment, AI Studio cannot read the mail, for example, while AI Studio is still starting."),
            MailTrustIssue.MAIL_NOT_FOUND => TB("AI Studio cannot find this mail anymore. It checks only the mails which the last sync found in the folders of the mailbox, and none in the spam folder or the trash."),
            MailTrustIssue.OWN_MAIL => TA("You wrote this mail yourself, so there is nothing to check."),
            MailTrustIssue.NO_PROVIDER => TB("No AI model may read this mail, so nobody rated its content."),
            MailTrustIssue.PROVIDER_FAILED => TB("The AI model which was to rate this mail failed, so nobody rated its content."),

            _ => TB("The AI model which was to rate this mail gave no usable answer, so nobody rated its content."),
        };
    }
}