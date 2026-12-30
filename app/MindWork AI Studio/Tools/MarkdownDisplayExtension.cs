using Markdig;
using Markdig.Extensions.Tables;
using Markdig.Extensions.TaskLists;
using Markdig.Parsers.Inlines;
using Markdig.Renderers;
using Markdig.Syntax;
using Markdig.Syntax.Inlines;

namespace AIStudio.Tools;

/// <summary>
/// Keeps a Markdown text which AI Studio shows from loading anything by itself and from leading anywhere but to the web,
/// a mail address, or a phone number: an image from the web becomes a link, any other image which is not embedded into the
/// text becomes its description, and any other link becomes its text. It also turns what MudMarkdown leaves out, such as
/// the boxes of tasks and footnotes, into something which MudMarkdown shows.
/// </summary>
/// <remarks>
/// A model writes the addresses of the images in its answer, and a prompt injection may steer it. Loading such an image
/// already hands its address to a stranger, and with it whatever the model put there, e.g., a part of the chat. It would
/// happen without a click, and again with each look at a stored chat. A link leaves that decision to the user, and names
/// the server which would get the address, because the description of the image is all they would see otherwise.
/// Embedded images load nothing; the pages of a document which AI Studio shows are such images.<br/>
/// <br/>
/// A link without a scheme would lead into AI Studio itself, e.g., to the endpoint which shows local files, and one with a
/// scheme such as "javascript" would run code there. Only a jump within the text, such as "#heading", needs no scheme.<br/>
/// <br/>
/// The extension changes the parsed document, not the text: what AI Studio stores, copies, and exports stays as the model
/// wrote it. The export follows the same rules with a filter of its own.
/// </remarks>
public sealed class MarkdownDisplayExtension : IMarkdownExtension
{
    private const string EMBEDDED_IMAGE_PREFIX = "data:image/";

    /// <summary>
    /// The schemes a link may have. The runtime opens the same ones in the system browser, see app_window.rs.
    /// </summary>
    private static readonly HashSet<string> LINK_SCHEMES = ["http", "https", "mailto", "tel"];

    /// <inheritdoc />
    public void Setup(MarkdownPipelineBuilder pipeline)
    {
        // Setting up the same builder twice must not apply the rules twice:
        pipeline.DocumentProcessed -= ApplyRules;
        pipeline.DocumentProcessed += ApplyRules;
        pipeline.InlineParsers.Replace<TaskListInlineParser>(new TaskBoxParser());
        if (!pipeline.InlineParsers.Contains<FootnoteMarkParser>())
            pipeline.InlineParsers.InsertBefore<LinkInlineParser>(new FootnoteMarkParser());
    }

    /// <inheritdoc />
    public void Setup(MarkdownPipeline pipeline, IMarkdownRenderer renderer)
    {
    }

    private static void ApplyRules(MarkdownDocument document)
    {
        // The footnotes come first, so that the rules reach a note which Markdig dropped:
        MarkdownFootnotes.Show(document);

        // The rules move and remove elements, so they need a list of their own to walk along. MudMarkdown leaves out a
        // character written as an entity, such as "&amp;", so it becomes the character itself:
        foreach (var entity in document.Descendants<HtmlEntityInline>().ToList())
            entity.ReplaceBy(new LiteralInline(entity.Transcoded));

        // It leaves out the box of a task as well, so the box becomes a character, the same one as in a Word document:
        foreach (var task in document.Descendants<TaskList>().ToList())
            task.ReplaceBy(new LiteralInline(task.Checked ? "☑" : "☐"));

        // And a table which has nothing but its header, unless another row follows:
        foreach (var table in document.Descendants<Table>().Where(table => table.Count is 1).ToList())
            table.Add(new TableRow());

        foreach (var autolink in document.Descendants<AutolinkInline>().ToList())
            ReplaceByLink(autolink);

        foreach (var link in document.Descendants<LinkInline>().ToList())
        {
            // An image which stood around this link took it along already:
            if (link.Parent is null)
                continue;

            if (link.IsImage)
                ApplyImageRule(link);
            else if (!MayBeOpened(link))
                ReplaceByContent(link);
        }
    }

    /// <summary>
    /// Replaces an address between angle brackets by a link, because MudMarkdown shows nothing for it.
    /// </summary>
    private static void ReplaceByLink(AutolinkInline autolink)
    {
        var link = new LinkInline(autolink.IsEmail ? $"mailto:{autolink.Url}" : autolink.Url, string.Empty);
        link.AppendChild(new LiteralInline(autolink.Url));
        autolink.ReplaceBy(link);
    }

    private static bool MayBeOpened(LinkInline link)
    {
        // A reference to a heading of the text has no address, it only knows the heading:
        if (link.Url is null)
            return true;

        var address = AsReadByBrowser(link.Url);
        return address.StartsWith('#') || LINK_SCHEMES.Contains(SchemeOf(address));
    }

    private static void ApplyImageRule(LinkInline image)
    {
        // An embedded image may be large, so we look at the start of its address before we read the whole of it:
        if (image.Url?.StartsWith(EMBEDDED_IMAGE_PREFIX, StringComparison.OrdinalIgnoreCase) is true)
            return;

        // An embedded file which is no image would bring its whole content as its address:
        var address = AsReadByBrowser(image.Url);
        var scheme = SchemeOf(address);
        var hasDescription = PlainFileExport.ToPlainText(image).Length > 0;
        if (scheme is not "data" && !hasDescription)
            image.AppendChild(new LiteralInline(address));

        if (scheme is not ("http" or "https") || IsInsideLink(image) || ServerOf(address) is not { } server)
        {
            ReplaceByContent(image);
            return;
        }

        image.IsImage = false;
        if (hasDescription)
            image.AppendChild(new LiteralInline($" ({server})"));

        // The description of an image may hold links, but a link cannot:
        foreach (var inner in image.Descendants<LinkInline>().Where(inner => !inner.IsImage).ToList())
            ReplaceByContent(inner);
    }

    /// <summary>
    /// Returns the name of the server which a browser would contact for a web address, or null when we cannot tell.
    /// </summary>
    /// <remarks>
    /// The name comes in its ASCII form, so that one which only looks like a known one, with a Cyrillic letter in it, say,
    /// shows a name nobody mistakes for it. For a few names, .NET has no such form: it throws, or returns them as written.
    /// </remarks>
    private static string? ServerOf(string address)
    {
        if (!Uri.TryCreate(address, UriKind.Absolute, out var uri))
            return null;

        try
        {
            var server = uri.IdnHost;
            return server.Length > 0 && server.All(char.IsAscii) ? server : null;
        }
        catch (UriFormatException)
        {
            return null;
        }
    }

    /// <remarks>
    /// The search of Markdig starts with the element itself, so it has to start with its parent here.
    /// </remarks>
    private static bool IsInsideLink(LinkInline link) => link.Parent?.ContainsParentOfType<LinkInline>() is true;

    /// <summary>
    /// Replaces a link or an image by what stands in it, such as the text of the link or the description of the image.
    /// </summary>
    /// <remarks>
    /// The content goes behind the link before the link disappears: in Markdig 1.5.1, InsertBefore does not tell the
    /// inserted element which one stands before it, and the text up to there gets lost.
    /// </remarks>
    internal static void ReplaceByContent(LinkInline link)
    {
        Inline previous = link;
        foreach (var child in link.ToList())
        {
            child.Remove();
            previous.InsertAfter(child);
            previous = child;
        }

        link.Remove();
    }

    /// <summary>
    /// Returns an address as a browser reads it: without the control characters and spaces around it, and without the tabs
    /// and line breaks inside it.
    /// </summary>
    /// <remarks>
    /// Markdown allows these characters in an address, written as HTML entities. Without this step, they would hide the
    /// scheme of an address from the rules, but not from the browser.
    /// </remarks>
    private static string AsReadByBrowser(string? address) => new string((address ?? string.Empty)
        .Where(character => character is not ('\t' or '\n' or '\r'))
        .SkipWhile(character => character <= ' ')
        .ToArray()).TrimEnd();

    /// <summary>
    /// Returns the scheme of an address in lowercase, such as "https", or an empty string for an address without one.
    /// </summary>
    private static string SchemeOf(string address)
    {
        var end = address.IndexOf(':');
        if (end <= 0 || !char.IsAsciiLetter(address[0]))
            return string.Empty;

        var scheme = address[..end];
        return scheme.All(character => char.IsAsciiLetterOrDigit(character) || character is '+' or '-' or '.') ? scheme.ToLowerInvariant() : string.Empty;
    }
}