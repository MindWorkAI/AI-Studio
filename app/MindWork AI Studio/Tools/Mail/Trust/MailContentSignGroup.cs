namespace AIStudio.Tools.Mail.Trust;

/// <summary>
/// What a sign in the content of a mail does for a fraud.
/// </summary>
public enum MailContentSignGroup
{
    /// <summary>
    /// What the mail wants. Honest mails want the same, so a demand alone says nothing.
    /// </summary>
    DEMAND,

    /// <summary>
    /// What makes the recipient follow without thinking. Advertising does so as well, so a pressure alone says nothing either.
    /// </summary>
    PRESSURE,

    /// <summary>
    /// A deception which speaks for itself.
    /// </summary>
    DECEPTION,
}