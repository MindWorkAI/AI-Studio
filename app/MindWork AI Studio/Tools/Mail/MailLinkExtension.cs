using Markdig;
using Markdig.Renderers;
using Markdig.Syntax;
using Markdig.Syntax.Inlines;

namespace AIStudio.Tools.Mail;

/// <summary>
/// Makes AI Studio ask before it opens a link of a mail, and say where the link leads.
/// </summary>
/// <remarks>
/// The text of a link says whatever its author wants, e.g., the address of a bank, and fraudsters
/// send such links by mail. So every link becomes a ConfirmedLink, see HighlightedMarkdown.<br/>
/// <br/>
/// The extension has to follow the MarkdownDisplayExtension, which turns images into links and
/// removes those which lead neither to the web nor to a mail address nor to a phone number.
/// </remarks>
internal sealed class MailLinkExtension : IMarkdownExtension
{
    /// <inheritdoc />
    public void Setup(MarkdownPipelineBuilder pipeline)
    {
        // Setting up the same builder twice must not run the replacement twice:
        pipeline.DocumentProcessed -= ReplaceLinks;
        pipeline.DocumentProcessed += ReplaceLinks;
    }

    /// <inheritdoc />
    public void Setup(MarkdownPipeline pipeline, IMarkdownRenderer renderer)
    {
    }

    private static void ReplaceLinks(MarkdownDocument document)
    {
        foreach (var link in document.Descendants<LinkInline>().Where(link => !link.IsImage).ToList())
        {
            // A jump within the mail leads nowhere else:
            if (link.Url is null || link.Url.StartsWith('#'))
                continue;

            // Without a target, nobody could tell the user where the link leads:
            if (MailLinkTarget.TryCreate(link.Url) is { } target)
                link.ReplaceBy(new MailLinkInline(target) { Span = link.Span });
            else
                MarkdownDisplayExtension.ReplaceByContent(link);
        }
    }
}