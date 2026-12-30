using Markdig.Syntax.Inlines;

namespace AIStudio.Tools.Mail;

/// <summary>
/// A link of a mail, with what stands in it, such as its text or an image. AI Studio asks the user before it opens one.
/// </summary>
/// <param name="target">Where the link leads.</param>
internal sealed class MailLinkInline(MailLinkTarget target) : ContainerInline
{
    /// <summary>
    /// Where the link leads.
    /// </summary>
    public MailLinkTarget Target { get; } = target;
}