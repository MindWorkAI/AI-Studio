using System.Net;
using HtmlAgilityPack;

// See WebPageContentExtractor: ParentNode returns null in practice.
// ReSharper disable ConditionIsAlwaysTrueOrFalseAccordingToNullableAPIContract

namespace AIStudio.Tools.Web;

/// <summary>
/// Turns the formulas of a page into the one shape the Markdown converter takes for a formula, see WebPageFormula.
/// </summary>
/// <remarks>
/// How a formula then reads in Markdown is up to MarkdownFormulas.
/// </remarks>
internal static class WebPageFormulas
{
    private const string FORMULA_CLASS = "math";

    /// <summary>
    /// Brings every formula below a node into the shape the Markdown converter knows.
    /// </summary>
    /// <param name="root">The node whose descendants are changed.</param>
    public static void Standardize(HtmlNode root)
    {
        foreach (var node in root.Descendants().Where(IsMarkedAsFormula).ToList())
            if (WebPageFormula.FromDelimited(WebUtility.HtmlDecode(node.InnerText)) is { } formula)
                Replace(node, formula);

        foreach (var math in root.Descendants("math").ToList())
            if ((MathElementReader.Read(math) ?? MathMlConverter.Convert(math)) is { } formula)
                Replace(math, formula);

        EquationTables.ReplaceWithLines(root);
    }

    /// <summary>
    /// Whether the page itself says that an element holds a formula, by a class such as math-container on Stack Exchange
    /// or mathjax-tex on Springer.
    /// </summary>
    /// <remarks>
    /// The class alone says little: mathematics may as well name a section about it. So the text has to stand between the
    /// signs of a formula, too.
    /// </remarks>
    private static bool IsMarkedAsFormula(HtmlNode node) =>
        node.Name is "span" or "div" &&
        node.GetAttributeValue("class", string.Empty).Contains(FORMULA_CLASS, StringComparison.OrdinalIgnoreCase) &&
        node.ChildNodes.All(child => child.NodeType is HtmlNodeType.Text);

    private static void Replace(HtmlNode node, WebPageFormula formula)
    {
        if (node.ParentNode is { } parent)
            parent.ReplaceChild(formula.ToElement(node.OwnerDocument), node);
    }
}