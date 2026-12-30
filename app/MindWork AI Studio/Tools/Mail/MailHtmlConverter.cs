using System.Globalization;
using System.Net;
using System.Text;

using AIStudio.Tools.Web;

using HtmlAgilityPack;

namespace AIStudio.Tools.Mail;

/// <summary>
/// Turns the HTML part of a mail into the Markdown a reader of that mail would see.
/// </summary>
/// <remarks>
/// A mail comes from a stranger, and HTML lets the stranger write text nobody sees but every model
/// reads. Before the conversion, everything goes which the reader would not see or which does
/// something on its own:
/// <list type="bullet">
///   <item>scripts, styles, comments and embedded objects;</item>
///   <item>hidden elements, by the rules web pages are read with (HtmlContentRules) and those only
///   a mail needs: a mail runs no scripts, so text with font-size:0 or opacity:0, or squeezed into
///   max-height:0 with overflow:hidden, never becomes visible;</item>
///   <item>every image, unless the user asked for it, cf. ToMarkdown with images;</item>
///   <item>links which run code or carry data of their own (javascript:, vbscript:, data:), so only
///   their text remains.</item>
/// </list>
/// Tables which only lay out a newsletter turn into plain blocks, see IsLayoutTable. The
/// conversion resolves the HTML entities, so the prompt injection filter reads the text the way
/// the reader does.
/// </remarks>
public static class MailHtmlConverter
{
    private static readonly HashSet<string> REMOVED_ELEMENT_NAMES = new(StringComparer.OrdinalIgnoreCase)
    {
        "head", "title", "meta", "link", "base", "script", "style", "noscript", "template", "iframe", "frame", "frameset",
        "object", "embed", "applet", "canvas", "svg", "math", "video", "audio", "source", "track", "map", "area",
        "button", "input", "select", "textarea", "colgroup", "col"
    };

    /// <summary>
    /// The parts of a table. A table within a table is not one of them: it is judged on its own.
    /// </summary>
    private static readonly HashSet<string> TABLE_PART_NAMES = new(StringComparer.OrdinalIgnoreCase)
    {
        "thead", "tbody", "tfoot", "tr", "td", "th", "caption"
    };

    private const string IMAGE_ELEMENT_NAME = "img";

    /// <summary>
    /// How long all shown images of a mail may be together, as data: URLs and with every repetition.
    /// </summary>
    /// <remarks>
    /// This leaves room for 20 MB of images, which Base64 makes a third longer, and for small ones to repeat.
    /// </remarks>
    private const int MAX_SHOWN_IMAGE_CHARACTERS = 32 * 1024 * 1024;

    private static readonly string[] URL_ATTRIBUTE_NAMES = ["href", "src", "action", "formaction", "background", "poster", "xlink:href"];

    private static readonly IReadOnlyDictionary<string, string> NO_IMAGES = new Dictionary<string, string>();

    /// <summary>
    /// Converts the HTML part of a mail, without any image.
    /// </summary>
    /// <param name="html">The HTML part, already decoded from its transfer encoding and charset.</param>
    /// <returns>The Markdown, empty when nothing visible remains.</returns>
    public static string ToMarkdown(string html) => ToMarkdown(html, NO_IMAGES, static markdown => markdown);

    /// <summary>
    /// Converts the HTML part of a mail with the images the user asked for.
    /// </summary>
    /// <remarks>
    /// An image stays only when it is in the given list, and then with the address from there. So no
    /// address of an image which the sender wrote gets into the Markdown, whatever the HTML looks like.
    /// </remarks>
    /// <param name="html">The HTML part, already decoded from its transfer encoding and charset.</param>
    /// <param name="shownImages">What to show for each image, as a data: URL by MailImageReference.Source.</param>
    /// <param name="shorten">Shortens the Markdown when it is too long to show. The content of the images is not in there yet, so it does not count.</param>
    /// <returns>The Markdown, empty when nothing visible remains.</returns>
    public static string ToMarkdown(string html, IReadOnlyDictionary<string, string> shownImages, Func<string, string> shorten)
    {
        if (string.IsNullOrWhiteSpace(html))
            return string.Empty;

        var root = LoadVisibleContent(html);
        var placeholders = ReplaceImages(root, shownImages);
        RemoveScriptAndDataUrls(root);
        FlattenLayoutTables(root);

        string markdown;
        try
        {
            markdown = HTMLParser.ParseToMarkdown(root.InnerHtml);
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            //
            // What the converter fails on depends on the HTML it got, and a mail should not lose its
            // text over it. Everything hidden is gone from the tree already, so its plain text is
            // what the reader sees, merely without the formatting:
            //
            markdown = WebUtility.HtmlDecode(root.InnerText);
        }

        //
        // The images themselves come last, so that nothing before has to work its way through
        // megabytes of Base64:
        //
        var body = new StringBuilder(shorten(MailTextNormalization.NormalizeBody(markdown)));
        foreach (var (source, placeholder) in placeholders)
            body.Replace(placeholder, shownImages[source]);

        return body.ToString();
    }

    /// <summary>
    /// Finds the images a reader of the mail would see, without loading any.
    /// </summary>
    /// <param name="html">The HTML part, already decoded from its transfer encoding and charset.</param>
    /// <returns>Each image once, in the order of the mail.</returns>
    public static IReadOnlyList<MailImageReference> FindImages(string html) => string.IsNullOrWhiteSpace(html)
        ? []
        : LoadVisibleContent(html).Descendants(IMAGE_ELEMENT_NAME).Select(ReadImage).OfType<MailImageReference>().Distinct().ToList();

    private static HtmlNode LoadVisibleContent(string html)
    {
        var document = new HtmlDocument();
        document.LoadHtml(html);

        // HtmlAgilityPack annotates SelectSingleNode as never returning null, which it does without a body:
        // ReSharper disable once NullCoalescingConditionIsAlwaysNotNullAccordingToAPIContract
        var root = document.DocumentNode.SelectSingleNode("//body") ?? document.DocumentNode;
        RemoveInvisibleNodes(root);
        return root;
    }

    /// <summary>
    /// Reads where an image comes from.
    /// </summary>
    /// <returns>The image, or null when it leads nowhere, e.g., to a file next to the mail.</returns>
    private static MailImageReference? ReadImage(HtmlNode node)
    {
        var source = WebUtility.HtmlDecode(node.GetAttributeValue("src", string.Empty)).Trim();
        if (source.StartsWith("cid:", StringComparison.OrdinalIgnoreCase) || source.StartsWith("data:", StringComparison.OrdinalIgnoreCase))
            return new(MailImageKind.EMBEDDED, source);

        return Uri.TryCreate(source, UriKind.Absolute, out var address) && (address.Scheme == Uri.UriSchemeHttp || address.Scheme == Uri.UriSchemeHttps)
            ? new(MailImageKind.WEB, source)
            : null;
    }

    /// <summary>
    /// Removes every image which is not to be shown, and gives the others a placeholder for an address.
    /// </summary>
    /// <remarks>
    /// The placeholders are random, so that no sender can write one into the text of a mail. An image
    /// may appear many times, e.g., as the bullet of a list, but only up to a total length: otherwise,
    /// a small mail could name a large image so often that it takes up all the memory.
    /// </remarks>
    /// <returns>The placeholder of each image which stays, by the source of the image.</returns>
    private static IReadOnlyDictionary<string, string> ReplaceImages(HtmlNode root, IReadOnlyDictionary<string, string> shownImages)
    {
        var placeholders = new Dictionary<string, string>(StringComparer.Ordinal);
        var remainingCharacters = MAX_SHOWN_IMAGE_CHARACTERS;
        foreach (var node in root.Descendants(IMAGE_ELEMENT_NAME).ToList())
        {
            if (ReadImage(node) is not { } image || !shownImages.TryGetValue(image.Source, out var shownImage) || shownImage.Length > remainingCharacters)
            {
                node.Remove();
                continue;
            }

            remainingCharacters -= shownImage.Length;
            if (!placeholders.TryGetValue(image.Source, out var placeholder))
            {
                placeholder = $"mail-image-{Guid.NewGuid():N}";
                placeholders.Add(image.Source, placeholder);
            }

            //
            // Nothing else of the element stays, e.g., no srcset. The description comes from the
            // sender, so it must not end the image in Markdown and begin something of its own:
            //
            var description = MailTextNormalization.NormalizeHeaderValue(WebUtility.HtmlDecode(node.GetAttributeValue("alt", string.Empty)));
            node.Attributes.RemoveAll();
            node.SetAttributeValue("src", placeholder);
            node.SetAttributeValue("alt", WebUtility.HtmlEncode(string.Concat(description.Where(character => character is not ('[' or ']' or '(' or ')' or '\\' or '`')))));
        }

        return placeholders;
    }

    private static void RemoveInvisibleNodes(HtmlNode root)
    {
        var invisibleNodes = root.Descendants()
            .Where(node => node.NodeType is HtmlNodeType.Comment || REMOVED_ELEMENT_NAMES.Contains(node.Name) || HtmlContentRules.IsHiddenByMarkup(node) || IsHiddenInMail(node))
            .Reverse()
            .ToList();

        foreach (var node in invisibleNodes)
            node.Remove();
    }

    /// <summary>
    /// Whether an inline style hides an element in a mail, beyond what hides it on a web page as well.
    /// </summary>
    private static bool IsHiddenInMail(HtmlNode node)
    {
        var style = HtmlContentRules.GetInlineStyle(node);
        if (node.Name.Equals(IMAGE_ELEMENT_NAME, StringComparison.OrdinalIgnoreCase) && IsTrackingPixel(node, style))
            return true;

        if (style.Count is 0)
            return false;

        // Outlook's own switch for hiding an element:
        if (style.GetValueOrDefault("mso-hide") is "all")
            return true;

        if (IsZeroLength(style.GetValueOrDefault("font-size")) || IsZeroLength(style.GetValueOrDefault("opacity")))
            return true;

        return style.GetValueOrDefault("overflow") is "hidden" && (IsZeroLength(style.GetValueOrDefault("max-height")) || IsZeroLength(style.GetValueOrDefault("height")));
    }

    /// <summary>
    /// Whether an image is at most one pixel wide or high, as those are which only tell the sender that somebody opened the mail.
    /// </summary>
    private static bool IsTrackingPixel(HtmlNode image, IReadOnlyDictionary<string, string> style) =>
        IsAtMostOnePixel(image.GetAttributeValue("width", string.Empty).Trim()) ||
        IsAtMostOnePixel(image.GetAttributeValue("height", string.Empty).Trim()) ||
        IsAtMostOnePixel(style.GetValueOrDefault("width")) ||
        IsAtMostOnePixel(style.GetValueOrDefault("height"));

    private static bool IsAtMostOnePixel(string? value) => IsZeroLength(value) || ReadLength(value, out var unit) <= 1 && unit is "" or "px";

    /// <summary>
    /// Whether a style value is zero, whatever its unit: 0, 0px, 0.0em and 0% all are.
    /// </summary>
    private static bool IsZeroLength(string? value) => ReadLength(value, out _) is 0;

    /// <summary>
    /// Reads the number a style value begins with.
    /// </summary>
    /// <param name="value">The value, e.g., "0.5em".</param>
    /// <param name="unit">What follows the number, e.g., "em".</param>
    /// <returns>The number, or null when the value begins with none.</returns>
    private static double? ReadLength(string? value, out string unit)
    {
        unit = string.Empty;
        if (string.IsNullOrEmpty(value))
            return null;

        var numberLength = 0;
        while (numberLength < value.Length && (char.IsAsciiDigit(value[numberLength]) || value[numberLength] is '.' or '+' or '-'))
            numberLength++;

        unit = value[numberLength..];
        return double.TryParse(value.AsSpan(0, numberLength), NumberStyles.Float, CultureInfo.InvariantCulture, out var number) ? number : null;
    }

    private static void RemoveScriptAndDataUrls(HtmlNode root)
    {
        foreach (var node in root.DescendantsAndSelf())
        {
            foreach (var attributeName in URL_ATTRIBUTE_NAMES)
            {
                if (HtmlContentRules.IsScriptOrDataUrl(node.GetAttributeValue(attributeName, string.Empty)))
                    node.Attributes.Remove(attributeName);
            }
        }
    }

    /// <summary>
    /// Turns the tables which only arrange a newsletter into plain blocks, cell by cell.
    /// </summary>
    /// <remarks>
    /// Mail programs know little CSS, so newsletters build their whole layout from tables nested in
    /// tables. Converted as tables, each would become a Markdown table with the rest of the mail in
    /// its cells, which costs tokens and tells nothing. A table which holds figures stays a table.
    /// </remarks>
    private static void FlattenLayoutTables(HtmlNode root)
    {
        // Decided for all tables before the first one changes, since a table holding another one is a layout table:
        var layoutTables = root.Descendants("table").Where(IsLayoutTable).ToList();
        foreach (var table in layoutTables)
        {
            foreach (var node in table.Descendants().Where(node => TABLE_PART_NAMES.Contains(node.Name) && OwningTable(node) == table).ToList())
                node.Name = "div";

            table.Name = "div";
        }
    }

    /// <summary>
    /// Whether a table only arranges the content around it: it says so (role=presentation), it
    /// holds another table, or none of its rows has more than one cell.
    /// </summary>
    private static bool IsLayoutTable(HtmlNode table)
    {
        if (table.GetAttributeValue("role", string.Empty).Equals("presentation", StringComparison.OrdinalIgnoreCase))
            return true;

        var ownNodes = table.Descendants().Where(node => OwningTable(node) == table).ToList();
        if (ownNodes.Any(node => node.Name.Equals("table", StringComparison.OrdinalIgnoreCase)))
            return true;

        return ownNodes
            .Where(node => node.Name.Equals("tr", StringComparison.OrdinalIgnoreCase))
            .All(row => row.ChildNodes.Count(cell => cell.Name is "td" or "th") <= 1);
    }

    /// <summary>
    /// The closest table above a node, i.e., the table a row or cell belongs to.
    /// </summary>
    private static HtmlNode? OwningTable(HtmlNode node) => node.Ancestors().FirstOrDefault(ancestor => ancestor.Name.Equals("table", StringComparison.OrdinalIgnoreCase));
}