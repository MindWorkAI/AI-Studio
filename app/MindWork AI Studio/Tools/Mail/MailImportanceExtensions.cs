using AIStudio.Tools.PluginSystem;

namespace AIStudio.Tools.Mail;

public static class MailImportanceExtensions
{
    private static string TB(string fallbackEN) => I18N.I.T(fallbackEN, typeof(MailImportanceExtensions).Namespace, nameof(MailImportanceExtensions));

    extension(MailImportance importance)
    {
        /// <summary>
        /// What the user reads about the importance, empty for a normal mail, which nobody marks.
        /// </summary>
        public string Label => importance switch
        {
            MailImportance.HIGH => TB("High importance"),
            MailImportance.LOW => TB("Low importance"),

            _ => string.Empty,
        };

        /// <summary>
        /// The icon next to the label, empty for a normal mail.
        /// </summary>
        public string Icon => importance switch
        {
            MailImportance.HIGH => AppIcons.MAIL_IMPORTANCE_HIGH,
            MailImportance.LOW => AppIcons.MAIL_IMPORTANCE_LOW,

            _ => string.Empty,
        };

        public Color Color => importance is MailImportance.HIGH ? Color.Error : Color.Default;
    }
}