using System.Net;
using HtmlAgilityPack;

namespace AIStudio.Tools.Web;

/// <summary>
/// A formula of a web page.
/// </summary>
/// <remarks>
/// As an element, it takes the one shape the Markdown converter knows for a formula: a span with the class math and either
/// inline or display, which holds nothing but LaTeX, as Pandoc writes it. The converter leaves the text of such a span as
/// it is, while it would put a backslash in front of every underscore and asterisk of any other text.
/// </remarks>
/// <param name="Latex">Its LaTeX, without the signs around it.</param>
/// <param name="IsDisplay">Whether it stands on a line of its own.</param>
internal sealed record WebPageFormula(string Latex, bool IsDisplay)
{
    private const string INLINE_CLASSES = "math inline";
    private const string DISPLAY_CLASSES = "math display";

    /// <summary>
    /// What stands around a formula which a script of the page typesets in the browser. The longer sign comes first,
    /// since $$ begins with $ as well.
    /// </summary>
    private static readonly Delimiter[] DELIMITERS =
    [
        new("$$", "$$", IsDisplay: true),
        new(@"\[", @"\]", IsDisplay: true),
        new(@"\(", @"\)", IsDisplay: false),
        new("$", "$", IsDisplay: false),
    ];

    /// <summary>
    /// Reads a text which stands between the signs of a formula as a whole, such as $x^2$.
    /// </summary>
    /// <param name="text">The text.</param>
    /// <returns>The formula, or null when the text is anything else.</returns>
    public static WebPageFormula? FromDelimited(string text)
    {
        var trimmedText = text.Trim();
        foreach (var delimiter in DELIMITERS)
        {
            if (trimmedText.Length <= delimiter.Open.Length + delimiter.Close.Length ||
                !trimmedText.StartsWith(delimiter.Open, StringComparison.Ordinal) ||
                !trimmedText.EndsWith(delimiter.Close, StringComparison.Ordinal))
                continue;

            // Two formulas with words between them begin and end with the same signs, too:
            var latex = trimmedText[delimiter.Open.Length..^delimiter.Close.Length];
            return latex.Contains(delimiter.Close, StringComparison.Ordinal) || string.IsNullOrWhiteSpace(latex) ? null : new(latex.Trim(), delimiter.IsDisplay);
        }

        return null;
    }

    /// <summary>
    /// Reads the element which ToElement creates.
    /// </summary>
    /// <param name="node">The node.</param>
    /// <returns>The formula, or null when the node is anything else.</returns>
    public static WebPageFormula? FromElement(HtmlNode node) =>
        node.Name is "span" && node.GetAttributeValue("class", string.Empty) is INLINE_CLASSES or DISPLAY_CLASSES
            ? new(WebUtility.HtmlDecode(node.InnerText), node.GetAttributeValue("class", string.Empty) is DISPLAY_CLASSES)
            : null;

    /// <summary>
    /// Creates the element which stands for the formula in the page.
    /// </summary>
    /// <param name="document">The page.</param>
    public HtmlNode ToElement(HtmlDocument document)
    {
        var element = document.CreateElement("span");
        element.SetAttributeValue("class", this.IsDisplay ? DISPLAY_CLASSES : INLINE_CLASSES);
        element.AppendChild(document.CreateTextNode(WebUtility.HtmlEncode(this.Latex)));
        return element;
    }

    /// <summary>
    /// Writes a further part of the formula, or another formula, behind it.
    /// </summary>
    /// <remarks>
    /// The part goes on a line of its own, since this one may end with a comment, as those of the Digital Library of
    /// Mathematical Functions do.
    /// </remarks>
    /// <param name="next">What follows.</param>
    /// <param name="isAnotherFormula">Whether it is a formula of its own, which LaTeX sets apart by a space.</param>
    public WebPageFormula Append(WebPageFormula next, bool isAnotherFormula) =>
        this with { Latex = $"{this.Latex}\n{(isAnotherFormula ? @"\qquad " : string.Empty)}{next.Latex}" };

    /// <summary>
    /// The signs in front of a formula and behind it.
    /// </summary>
    private sealed record Delimiter(string Open, string Close, bool IsDisplay);
}