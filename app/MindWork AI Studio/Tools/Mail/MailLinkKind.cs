namespace AIStudio.Tools.Mail;

/// <summary>
/// What a link of a mail leads to.
/// </summary>
public enum MailLinkKind
{
    /// <summary>
    /// A page or a file on the web, which the browser opens.
    /// </summary>
    WEB,

    /// <summary>
    /// A new mail, which the mail program opens.
    /// </summary>
    MAIL,

    /// <summary>
    /// A phone call.
    /// </summary>
    PHONE,
}