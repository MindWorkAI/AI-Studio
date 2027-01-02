using AIStudio.Tools.PluginSystem;

namespace AIStudio.Tools.Mail.Trust;

public static class MailTrustSignalExtensions
{
    private static string TB(string fallbackEN) => I18N.I.T(fallbackEN, typeof(MailTrustSignalExtensions).Namespace, nameof(MailTrustSignalExtensions));

    private static string TA(string fallbackEN) => I18N.I.TA(fallbackEN, typeof(MailTrustSignalExtensions).Namespace, nameof(MailTrustSignalExtensions));

    extension(MailTrustSignal signal)
    {
        /// <summary>
        /// What the user reads about a signal, or empty for a mere hint, which says nothing by itself.
        /// </summary>
        /// <remarks>
        /// Whoever wrote the mail chose the names in it, so show the text as plain text only.
        /// </remarks>
        public string Explanation => signal.Kind switch
        {
            MailTrustSignalKind.DOMAIN_LOOKS_LIKE_KNOWN_ONE => string.Format(TA("The domain '{0}' looks like '{1}', which you know, but it is another one."), MailDomains.Describe(signal.Subject), MailDomains.Describe(signal.Reference)),
            MailTrustSignalKind.DOMAIN_MIXES_SCRIPTS => string.Format(TB("The domain '{0}' mixes letters of several scripts, so that it looks like an ordinary one."), MailDomains.Describe(signal.Subject)),
            MailTrustSignalKind.KNOWN_NAME_WITH_OTHER_ADDRESS => string.Format(TA("You know the name of the sender with the address '{1}', but this mail comes from '{0}'."), signal.Subject, signal.Reference),
            MailTrustSignalKind.NAME_CONTAINS_OTHER_ADDRESS => string.Format(TB("The name of the sender contains the address '{0}', but the mail comes from '{1}'."), signal.Subject, signal.Reference),
            MailTrustSignalKind.REPLY_GOES_TO_OTHER_DOMAIN => string.Format(TB("An answer would go to '{0}' instead of the sender '{1}'."), signal.Subject, signal.Reference),
            MailTrustSignalKind.SEVERAL_SENDERS => string.Format(TB("The mail names {0} senders, while an ordinary mail has only one."), signal.Subject),
            MailTrustSignalKind.LINK_NAMES_OTHER_SERVER => string.Format(TB("The text of a link names '{1}', but the link leads to '{0}'."), MailDomains.Describe(signal.Subject), MailDomains.Describe(signal.Reference)),
            MailTrustSignalKind.LINK_TO_IP_ADDRESS => string.Format(TB("A link leads to '{0}', a server without a name."), signal.Subject),
            MailTrustSignalKind.LINK_TO_IMITATED_DOMAIN when signal.Reference.Length is 0 => string.Format(TB("A link leads to '{0}', which mixes letters of several scripts, so that it looks like an ordinary name."), MailDomains.Describe(signal.Subject)),
            MailTrustSignalKind.LINK_TO_IMITATED_DOMAIN => string.Format(TA("A link leads to '{0}', which looks like '{1}', a domain you know, but it is another one."), MailDomains.Describe(signal.Subject), MailDomains.Describe(signal.Reference)),
            MailTrustSignalKind.RISKY_ATTACHMENT => string.Format(TB("The attachment '{0}' is of a kind which can run a program or open a forged form."), signal.Subject),

            _ => string.Empty,
        };
    }
}