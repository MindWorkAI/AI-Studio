using AIStudio.Tools.PluginSystem;

namespace AIStudio.Tools.Mail.Trust;

public static class MailAuthenticityExtensions
{
    private static string TA(string fallbackEN) => I18N.I.TA(fallbackEN, typeof(MailAuthenticityExtensions).Namespace, nameof(MailAuthenticityExtensions));

    extension(MailAuthenticity authenticity)
    {
        /// <summary>
        /// What the user reads about what their mail server found out.
        /// </summary>
        public string Explanation => authenticity switch
        {
            MailAuthenticity.CONFIRMED => TA("Your mail server confirmed that the mail comes from the domain of the sender. This does not tell whether the sender is honest, since fraudsters have domains of their own as well."),
            MailAuthenticity.FAILED => TA("According to your mail server, the mail does not meet the rules of the domain it claims to come from. This also happens to harmless mails, for example, when they were forwarded or come from a mailing list."),

            _ => TA("Your mail server says nothing reliable about whether the mail comes from the domain of the sender. Many harmless mails are like this, especially internal ones."),
        };

        /// <summary>
        /// The icon next to the explanation.
        /// </summary>
        public string Icon => authenticity switch
        {
            MailAuthenticity.CONFIRMED => AppIcons.SUCCESS,
            MailAuthenticity.FAILED => AppIcons.WARNING,

            _ => AppIcons.UNKNOWN,
        };

        public Color Color => authenticity switch
        {
            MailAuthenticity.CONFIRMED => Color.Success,
            MailAuthenticity.FAILED => Color.Warning,

            _ => Color.Default,
        };
    }
}