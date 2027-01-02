namespace AIStudio.Tools.Mail.Trust;

/// <summary>
/// Whether the mail server of the user confirmed that a mail comes from the domain of its sender.
/// </summary>
/// <remarks>
/// This says nothing about the intentions of the sender: whoever owns a domain can have it confirmed.
/// </remarks>
public enum MailAuthenticity
{
    /// <summary>
    /// The server said nothing AI Studio could rely on. Many harmless mails are like this, internal ones above all.
    /// </summary>
    UNKNOWN,

    /// <summary>
    /// The server confirmed the domain.
    /// </summary>
    CONFIRMED,

    /// <summary>
    /// The server found that the mail does not fulfill the rules of the domain. Mailing lists and forwarding cause this as well.
    /// </summary>
    FAILED,
}