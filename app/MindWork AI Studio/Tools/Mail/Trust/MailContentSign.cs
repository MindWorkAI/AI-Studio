namespace AIStudio.Tools.Mail.Trust;

/// <summary>
/// A warning sign which a model finds in the content of a mail, such as a demand for a password.
/// </summary>
/// <remarks>
/// The model writes these names, see the prompt of MailTrustOperation, which also draws the line to harmless mails. What the
/// signs mean for the level follows from their group, see MailTrustLimits.
/// </remarks>
public enum MailContentSign
{
    /// <summary>
    /// The recipient should pay, or use another bank account than before.
    /// </summary>
    ASKS_FOR_PAYMENT,

    /// <summary>
    /// The recipient should log in, or give away a password or a code.
    /// </summary>
    ASKS_FOR_LOGIN,

    /// <summary>
    /// The recipient should hand over sensitive documents or data, such as bank statements.
    /// </summary>
    ASKS_FOR_SENSITIVE_DATA,

    /// <summary>
    /// The recipient should open an attachment.
    /// </summary>
    ASKS_TO_OPEN_ATTACHMENT,

    /// <summary>
    /// The mail is in a hurry, or threatens with something.
    /// </summary>
    URGES_OR_THREATENS,

    /// <summary>
    /// The mail promises something which sounds too good to be true.
    /// </summary>
    TEMPTING_OFFER,

    /// <summary>
    /// The recipient should tell nobody.
    /// </summary>
    ASKS_FOR_SECRECY,

    /// <summary>
    /// The mail greets somebody else than the recipient.
    /// </summary>
    ADDRESSES_SOMEBODY_ELSE,

    /// <summary>
    /// The mail claims to come from somebody to whom neither its sender nor its links belong.
    /// </summary>
    PRETENDS_TO_BE_SOMEBODY_ELSE,
}