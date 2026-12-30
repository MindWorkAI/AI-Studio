namespace AIStudio.Tools.Mail;

/// <summary>
/// Why an image of a mail stays away, also when the user tries again.
/// </summary>
public enum MailImageIssue
{
    /// <summary>
    /// It is none of the kinds of images AI Studio shows, cf. RasterImageSignature.
    /// </summary>
    NOT_SUPPORTED,

    /// <summary>
    /// It is too large, or the images shown already use up what one mail may show, cf. MailImages.
    /// </summary>
    TOO_LARGE,

    /// <summary>
    /// The text of the mail names an image which did not come with the mail.
    /// </summary>
    NOT_IN_MAIL,

    /// <summary>
    /// Its address leads to a server which is not on the public internet, cf. MailWebImages.
    /// </summary>
    INTERNAL_SERVER,
}