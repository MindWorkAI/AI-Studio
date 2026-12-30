using System.Net;
using HtmlAgilityPack;

// See WebPageContentExtractor: ParentNode returns null in practice.
// ReSharper disable ConditionIsAlwaysTrueOrFalseAccordingToNullableAPIContract

namespace AIStudio.Tools.Web;

/// <summary>
/// Turns the formulas of a page into the one shape the Markdown converter takes for a formula.
/// </summary>
/// <remarks>
/// That shape is a span with the class math and either inline or display, which holds nothing but LaTeX, as Pandoc
/// writes it. The converter leaves the text of such a span as it is, while it would put a backslash in front of every
/// underscore and asterisk of any other text.
/// </remarks>
internal static class WebPageFormulas
{
    private const string FORMULA_CLASS = "math";
    private const string INLINE_CLASSES = "math inline";
    private const string DISPLAY_CLASSES = "math display";

    /// <summary>
    /// What stands around a formula which a script of the page typesets in the browser. The longer sign comes first,
    /// since $$ begins with $ as well.
    /// </summary>
    private static readonly FormulaDelimiter[] DELIMITERS =
    [
        new("$$", "$$", IsDisplay: true),
        new(@"\[", @"\]", IsDisplay: true),
        new(@"\(", @"\)", IsDisplay: false),
        new("$", "$", IsDisplay: false),
    ];

    /// <summary>
    /// Brings every formula below a node into the shape the Markdown converter knows.
    /// </summary>
    /// <param name="root">The node whose descendants are changed.</param>
    public static void Standardize(HtmlNode root)
    {
        foreach (var node in root.Descendants().Where(IsMarkedAsFormula).ToList())
            if (FindDelimitedFormula(node) is { } formula)
                Replace(node, formula);
    }

    /// <summary>
    /// Whether the page itself says that an element holds a formula, by a class such as math-container on Stack Exchange
    /// or mathjax-tex on Springer.
    /// </summary>
    private static bool IsMarkedAsFormula(HtmlNode node) =>
        node.Name is "span" or "div" && node.GetAttributeValue("class", string.Empty).Contains(FORMULA_CLASS, StringComparison.OrdinalIgnoreCase);

    /// <summary>
    /// Reads the formula of an element whose whole text stands between the signs of a formula, or returns null.
    /// </summary>
    /// <remarks>
    /// The class alone says little: mathematics may as well name a section about it. So only the signs count.
    /// </remarks>
    private static Formula? FindDelimitedFormula(HtmlNode node)
    {
        if (node.ChildNodes.Any(child => child.NodeType is not HtmlNodeType.Text))
            return null;

        var text = WebUtility.HtmlDecode(node.InnerText).Trim();
        foreach (var delimiter in DELIMITERS)
        {
            if (text.Length <= delimiter.Open.Length + delimiter.Close.Length || !text.StartsWith(delimiter.Open, StringComparison.Ordinal) || !text.EndsWith(delimiter.Close, StringComparison.Ordinal))
                continue;

            // Two formulas with words between them begin and end with the same signs, too:
            var latex = text[delimiter.Open.Length..^delimiter.Close.Length];
            return latex.Contains(delimiter.Close, StringComparison.Ordinal) || string.IsNullOrWhiteSpace(latex) ? null : new(latex.Trim(), delimiter.IsDisplay);
        }

        return null;
    }

    private static void Replace(HtmlNode node, Formula formula)
    {
        if (node.ParentNode is not { } parent)
            return;

        var replacement = HtmlNode.CreateNode("<span></span>");
        replacement.SetAttributeValue("class", formula.IsDisplay ? DISPLAY_CLASSES : INLINE_CLASSES);
        replacement.InnerHtml = WebUtility.HtmlEncode(formula.Latex);
        parent.ReplaceChild(replacement, node);
    }

    /// <summary>
    /// The signs in front of a formula and behind it.
    /// </summary>
    private sealed record FormulaDelimiter(string Open, string Close, bool IsDisplay);

    /// <summary>
    /// A formula of the page.
    /// </summary>
    /// <param name="Latex">The LaTeX, without the signs around it.</param>
    /// <param name="IsDisplay">Whether the formula stands on a line of its own.</param>
    private sealed record Formula(string Latex, bool IsDisplay);
}