using AIStudio.Tools.PluginSystem;

namespace AIStudio.Tools.Mail;

public static class MailImageIssueExtensions
{
    private static string TB(string fallbackEN) => I18N.I.T(fallbackEN, typeof(MailImageIssueExtensions).Namespace, nameof(MailImageIssueExtensions));

    extension(MailImageIssue issue)
    {
        /// <summary>
        /// Tells the user what keeps images away.
        /// </summary>
        /// <param name="count">How many images it is.</param>
        /// <returns>The text for the user.</returns>
        public string Describe(int count) => issue switch
        {
            MailImageIssue.NOT_SUPPORTED => string.Format(TB("Neither PNG, nor JPEG, nor GIF, nor WebP, which are the only kinds of images AI Studio shows in mails: {0}"), count.CompactCount()),
            MailImageIssue.TOO_LARGE => string.Format(TB("Too large, since AI Studio shows up to {0} images per mail, with up to {1} each and {2} in total: {3}"), MailImages.MAX_IMAGES.CompactCount(), ((long)MailImages.MAX_IMAGE_BYTES).FileSize(), ((long)MailImages.MAX_TOTAL_BYTES).FileSize(), count.CompactCount()),
            MailImageIssue.NOT_IN_MAIL => string.Format(TB("Named by the mail, but not part of it: {0}"), count.CompactCount()),
            MailImageIssue.INTERNAL_SERVER => string.Format(TB("On servers of an internal network, which AI Studio never asks for the images of a mail: {0}"), count.CompactCount()),

            _ => string.Empty,
        };
    }
}