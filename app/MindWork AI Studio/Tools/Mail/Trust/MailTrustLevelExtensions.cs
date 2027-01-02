using AIStudio.Tools.PluginSystem;

namespace AIStudio.Tools.Mail.Trust;

public static class MailTrustLevelExtensions
{
    private static string TB(string fallbackEN) => I18N.I.T(fallbackEN, typeof(MailTrustLevelExtensions).Namespace, nameof(MailTrustLevelExtensions));

    private static string TA(string fallbackEN) => I18N.I.TA(fallbackEN, typeof(MailTrustLevelExtensions).Namespace, nameof(MailTrustLevelExtensions));

    extension(MailTrustLevel level)
    {
        /// <summary>
        /// What the user reads as the level. It names the warning signs and never promises that a mail is safe.
        /// </summary>
        public string Label => level switch
        {
            MailTrustLevel.NO_WARNING_SIGNS => TB("No warning signs"),
            MailTrustLevel.HARDLY_ANY_WARNING_SIGNS => TB("Hardly any warning signs"),
            MailTrustLevel.SUSPICIOUS => TB("Suspicious"),
            MailTrustLevel.PROBABLY_FRAUD => TB("Probably fraud"),

            _ => TB("Unclear"),
        };

        /// <summary>
        /// What the level means for the user, in one or two sentences.
        /// </summary>
        public string Explanation => level switch
        {
            MailTrustLevel.NO_WARNING_SIGNS => TA("Nothing about this mail looks wrong, your mail server confirmed the sender, and you wrote to them before."),
            MailTrustLevel.HARDLY_ANY_WARNING_SIGNS => TB("Hardly anything about this mail looks wrong."),
            MailTrustLevel.SUSPICIOUS => TA("Something about this mail looks wrong. Before you open a link or an attachment, or send an answer, ask the sender in another way whether the mail is theirs."),
            MailTrustLevel.PROBABLY_FRAUD => TA("This mail looks like an attempt to deceive you. Please do not answer it, and open neither its links nor its attachments."),

            _ => TB("What is known about this mail does not suffice to tell whether it is genuine."),
        };

        /// <summary>
        /// The icon next to the label.
        /// </summary>
        public string Icon => level switch
        {
            MailTrustLevel.NO_WARNING_SIGNS => AppIcons.MAIL_TRUST_NO_WARNING_SIGNS,
            MailTrustLevel.HARDLY_ANY_WARNING_SIGNS => AppIcons.MAIL_TRUST_HARDLY_ANY_WARNING_SIGNS,
            MailTrustLevel.SUSPICIOUS => AppIcons.MAIL_TRUST_SUSPICIOUS,
            MailTrustLevel.PROBABLY_FRAUD => AppIcons.MAIL_TRUST_PROBABLY_FRAUD,

            _ => AppIcons.MAIL_TRUST_UNCLEAR,
        };

        /// <summary>
        /// The color of the icon. Only the best level is green, since people read green as an all-clear: it takes a sender whom the server confirmed and the user wrote to.
        /// </summary>
        public Color Color => level switch
        {
            MailTrustLevel.NO_WARNING_SIGNS => Color.Success,
            MailTrustLevel.SUSPICIOUS => Color.Warning,
            MailTrustLevel.PROBABLY_FRAUD => Color.Error,

            _ => Color.Info,
        };
    }
}