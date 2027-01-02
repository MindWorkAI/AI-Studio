namespace AIStudio.Tools.Mail.Trust;

/// <summary>
/// How clearly a mail shows warning signs of a fraud, from none to many.
/// </summary>
/// <remarks>
/// The levels name what was found, not whether the mail can be trusted: no check can promise that. They are ordered, so
/// that the worse one of two levels is the larger one. The database keeps them by name.
/// </remarks>
public enum MailTrustLevel
{
    /// <summary>
    /// Nothing looks wrong, the server confirmed the sender, and the user wrote to them before.
    /// </summary>
    NO_WARNING_SIGNS,

    /// <summary>
    /// Hardly anything looks wrong.
    /// </summary>
    HARDLY_ANY_WARNING_SIGNS,

    /// <summary>
    /// Nobody can tell from what is known.
    /// </summary>
    UNCLEAR,

    /// <summary>
    /// Something looks wrong.
    /// </summary>
    SUSPICIOUS,

    /// <summary>
    /// The mail looks like an attempt to deceive the user. Only a model says so, never the facts alone.
    /// </summary>
    PROBABLY_FRAUD,
}