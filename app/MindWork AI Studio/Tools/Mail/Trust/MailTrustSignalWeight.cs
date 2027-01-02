namespace AIStudio.Tools.Mail.Trust;

/// <summary>
/// How much something AI Studio noticed about a mail says.
/// </summary>
public enum MailTrustSignalWeight
{
    /// <summary>
    /// Worth a thought, but common among harmless mails as well. Only the model learns about it.
    /// </summary>
    HINT,

    /// <summary>
    /// A warning sign, though there may be a harmless reason for it.
    /// </summary>
    WARNING,

    /// <summary>
    /// A domain made to look like another one. Nobody does so by accident, so the model cannot talk it away.
    /// </summary>
    IMITATION,
}