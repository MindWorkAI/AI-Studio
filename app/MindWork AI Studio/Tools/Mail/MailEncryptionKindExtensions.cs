using AIStudio.Tools.PluginSystem;

namespace AIStudio.Tools.Mail;

public static class MailEncryptionKindExtensions
{
    private static string TB(string fallbackEN) => I18N.I.T(fallbackEN, typeof(MailEncryptionKindExtensions).Namespace, nameof(MailEncryptionKindExtensions));

    private static string TA(string fallbackEN) => I18N.I.TA(fallbackEN, typeof(MailEncryptionKindExtensions).Namespace, nameof(MailEncryptionKindExtensions));

    extension(MailEncryptionKind encryptionKind)
    {
        /// <summary>
        /// What the user reads about the encryption, empty for a mail which is readable.
        /// </summary>
        public string Label => encryptionKind switch
        {
            MailEncryptionKind.NONE => string.Empty,
            MailEncryptionKind.SMIME => TB("Encrypted (S/MIME)"),
            MailEncryptionKind.SMIME_OPAQUE_SIGNED => TB("Enclosed in its signature (S/MIME)"),
            MailEncryptionKind.PGP_MIME or MailEncryptionKind.PGP_INLINE => TB("Encrypted (PGP)"),
            MailEncryptionKind.MICROSOFT_IRM => TB("Protected (Microsoft Information Rights Management)"),

            _ => TB("Encrypted"),
        };

        /// <summary>
        /// Why AI Studio does not show the content of the mail, and where the user can read it.
        /// </summary>
        public string Explanation => encryptionKind switch
        {
            MailEncryptionKind.NONE => string.Empty,
            MailEncryptionKind.SMIME_OPAQUE_SIGNED => TA("The content of this mail is enclosed in its S/MIME signature, which AI Studio cannot open. So you see only what the header of the mail says. To read the mail, please open it in your mail program."),
            MailEncryptionKind.MICROSOFT_IRM => TA("This mail is protected with Microsoft Information Rights Management, which AI Studio cannot open. So you see only what the header of the mail says. To read the mail, please open it in your mail program."),

            _ => TA("This mail is encrypted, and AI Studio cannot decrypt it. So you see only what the header of the mail says. To read the mail, please open it in your mail program."),
        };
    }
}