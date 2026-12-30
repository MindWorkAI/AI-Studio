using System.Text.RegularExpressions;
using HtmlAgilityPack;
using ReverseMarkdown;
using ReverseMarkdown.Dom;

// See WebPageContentExtractor: ParentNode returns null in practice.
// ReSharper disable ConditionIsAlwaysTrueOrFalseAccordingToNullableAPIContract

namespace AIStudio.Tools.Web;

/// <summary>
/// Writes the MathML of a formula as LaTeX, for pages which do not carry its LaTeX, such as those of Wikibooks.
/// </summary>
internal static partial class MathMlConverter
{
    /// <summary>
    /// The most levels of elements a formula may have. A continued fraction takes a few for each of its lines, while the
    /// library calls itself for each level, and a page could end the app this way.
    /// </summary>
    private const int MAX_LEVELS = 200;

    /// <summary>
    /// The converter for single formulas.
    /// </summary>
    /// <remarks>
    /// Never use this step for a whole page: it replaces the visible text of any element by attributes such as
    /// data-formula, whatever the page writes there.
    /// </remarks>
    private static readonly Converter CONVERTER = CreateConverter();

    /// <summary>
    /// Converts a math element.
    /// </summary>
    /// <remarks>
    /// Whether or not it succeeds, the element loses the annotations and every attribute but display, which a reader does
    /// not see. MathElementReader found no LaTeX there, and the library would take, e.g., the alternative text or the
    /// attribute data-tex for the formula, whatever it says.
    /// </remarks>
    /// <param name="math">The element, which is changed.</param>
    /// <returns>The formula, or null when the element holds something else than MathML.</returns>
    public static WebPageFormula? Convert(HtmlNode math)
    {
        foreach (var attribute in math.Attributes.Where(attribute => attribute.Name is not "display").ToList())
            attribute.Remove();

        foreach (var annotation in math.Descendants().Where(node => node.Name is "annotation" or "annotation-xml").ToList())
            annotation.Remove();

        if (HasTooManyLevels(math))
            return null;

        WriteStacksAsTables(math);

        // Anything but a formula ends the element while the library reads it, and the formula would lose a part:
        var nodes = CONVERTER.Parse(math.OuterHtml).Descendants().Where(node => node is not MdParagraph).ToList();
        return nodes is [MdMath formula] && !string.IsNullOrWhiteSpace(formula.Literal)
            ? new(EscapeSigns(formula.Literal), formula.Display)
            : null;
    }

    private static Converter CreateConverter()
    {
        var config = new Config();
        config.Preprocess.StandardizeMath();
        return new Converter(config);
    }

    private static bool HasTooManyLevels(HtmlNode math)
    {
        var level = new List<HtmlNode> { math };
        for (var count = 0; level.Count > 0; count++)
        {
            if (count > MAX_LEVELS)
                return true;

            level = level.SelectMany(node => node.ChildNodes).ToList();
        }

        return false;
    }

    /// <summary>
    /// Turns every fraction without a line into a table with one column.
    /// </summary>
    /// <remarks>
    /// Such a fraction is no division but, e.g., a binomial coefficient, and the library writes \frac for it.
    /// </remarks>
    private static void WriteStacksAsTables(HtmlNode math)
    {
        foreach (var stack in math.Descendants("mfrac").Where(HasNoLine).ToList())
        {
            foreach (var entry in stack.ChildNodes.Where(child => child.NodeType is HtmlNodeType.Element).ToList())
            {
                var row = math.OwnerDocument.CreateElement("mtr");
                var cell = math.OwnerDocument.CreateElement("mtd");
                stack.ReplaceChild(row, entry);
                row.AppendChild(cell);
                cell.AppendChild(entry);
            }

            stack.Name = "mtable";
        }
    }

    /// <summary>
    /// Whether the line has a thickness of zero, whatever its unit, as in 0px or 0.0em.
    /// </summary>
    private static bool HasNoLine(HtmlNode fraction)
    {
        var digits = fraction.GetAttributeValue("linethickness", string.Empty).Where(char.IsAsciiDigit).ToList();
        return digits.Count > 0 && digits.All(digit => digit is '0');
    }

    /// <summary>
    /// Escapes the signs which mean something else in LaTeX. The library does so for operators, but not for words.
    /// </summary>
    private static string EscapeSigns(string latex) => CommandOrSignRegex().Replace(latex, match => match.Value is "$" or "%" ? $@"\{match.Value}" : match.Value);

    [GeneratedRegex(@"\\.|[$%]", RegexOptions.Singleline)]
    private static partial Regex CommandOrSignRegex();
}