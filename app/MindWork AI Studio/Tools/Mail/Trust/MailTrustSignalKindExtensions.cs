namespace AIStudio.Tools.Mail.Trust;

/// <summary>
/// What AI Studio knows about the kinds of signals.
/// </summary>
public static class MailTrustSignalKindExtensions
{
    /// <param name="kind">The kind of a signal.</param>
    extension(MailTrustSignalKind kind)
    {
        /// <summary>
        /// How much a signal of this kind says.
        /// </summary>
        public MailTrustSignalWeight Weight => kind switch
        {
            MailTrustSignalKind.DOMAIN_LOOKS_LIKE_KNOWN_ONE => MailTrustSignalWeight.IMITATION,
            MailTrustSignalKind.DOMAIN_MIXES_SCRIPTS => MailTrustSignalWeight.IMITATION,

            MailTrustSignalKind.DOMAIN_IS_SIMILAR_TO_KNOWN_ONE => MailTrustSignalWeight.HINT,
            MailTrustSignalKind.DOMAIN_HAS_FOREIGN_LETTERS => MailTrustSignalWeight.HINT,
            MailTrustSignalKind.OTHER_RETURN_PATH => MailTrustSignalWeight.HINT,

            _ => MailTrustSignalWeight.WARNING,
        };
    }
}