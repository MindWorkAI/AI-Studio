namespace AIStudio.Tools.Mail;

/// <summary>
/// Where an image of a mail comes from.
/// </summary>
public enum MailImageKind
{
    /// <summary>
    /// It came with the mail, as a part of its own (cid:) or within the HTML (data:).
    /// </summary>
    EMBEDDED,

    /// <summary>
    /// It lies on a web server, which learns that somebody opened the mail as soon as the image is loaded.
    /// </summary>
    WEB,
}