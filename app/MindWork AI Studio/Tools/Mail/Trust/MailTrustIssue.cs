namespace AIStudio.Tools.Mail.Trust;

/// <summary>
/// Why no model rated the warning signs of a mail.
/// </summary>
public enum MailTrustIssue
{
    /// <summary>
    /// A model rated the mail.
    /// </summary>
    NONE,

    /// <summary>
    /// The index cannot be read right now.
    /// </summary>
    INDEX_NOT_AVAILABLE,

    /// <summary>
    /// The index no longer holds the mail, or its mailbox is not there or not allowed anymore.
    /// </summary>
    MAIL_NOT_FOUND,

    /// <summary>
    /// The user wrote the mail.
    /// </summary>
    OWN_MAIL,

    /// <summary>
    /// None of the configured providers may see the mail.
    /// </summary>
    NO_PROVIDER,

    /// <summary>
    /// The provider refused or broke off the request, see MailTrustOutcome.ProviderMessage.
    /// </summary>
    PROVIDER_FAILED,

    /// <summary>
    /// The model answered, but not with a rating, not even the second time.
    /// </summary>
    NO_USABLE_ANSWER,
}