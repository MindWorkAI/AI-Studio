using System.Net;
using System.Text.Json;
using HtmlAgilityPack;

namespace AIStudio.Tools.Web;

/// <summary>
/// Reads the LaTeX which a page carries along with the MathML of a formula.
/// </summary>
/// <remarks>
/// MathML describes how a formula looks, and its text alone reads b2−4ac for the discriminant. Most pages are written in
/// LaTeX, though, and keep it next to the MathML, each software in a place of its own. A reader does not see that
/// place, so it may say something else than the formula. What counts is what the model reads, and all of it passes the prompt
/// injection filter as a part of the page.
/// </remarks>
internal static class MathElementReader
{
    /// <summary>
    /// The most characters of the data MediaWiki keeps at a formula. Its longest formulas take a few thousand.
    /// </summary>
    private const int MAX_MEDIA_WIKI_DATA_CHARACTERS = 64 * 1024;

    private const int MAX_MEDIA_WIKI_DATA_DEPTH = 8;

    /// <summary>
    /// What LaTeX needs for almost every formula, while a sentence about a formula holds none of it.
    /// </summary>
    private static readonly char[] LATEX_SIGNS = ['\\', '^', '_', '{'];

    /// <summary>
    /// Reads the formula of a math element.
    /// </summary>
    /// <param name="math">The element.</param>
    /// <returns>The formula, or null when the page does not carry its LaTeX.</returns>
    public static WebPageFormula? Read(HtmlNode math)
    {
        var latex = ReadAnnotation(math) ?? ReadMediaWikiData(math) ?? ReadAlternativeText(math);
        if (latex is null)
            return null;

        // Some software keeps the signs around the formula as well:
        var isDisplay = IsDisplay(math);
        return WebPageFormula.FromDelimited(latex) is { } formula
            ? formula with { IsDisplay = isDisplay || formula.IsDisplay }
            : new(latex, isDisplay);
    }

    private static bool IsDisplay(HtmlNode math) =>
        math.GetAttributeValue("display", string.Empty).Equals("block", StringComparison.OrdinalIgnoreCase) ||
        math.Ancestors("span").Any(span => span.HasClass("katex-display"));

    /// <summary>
    /// Reads what LaTeXML, KaTeX, and Pandoc write, and with LaTeXML every paper on arXiv.
    /// </summary>
    private static string? ReadAnnotation(HtmlNode math) =>
        math.Descendants("annotation")
            .Where(annotation => annotation.GetAttributeValue("encoding", string.Empty).Contains("tex", StringComparison.OrdinalIgnoreCase))
            .Select(annotation => TextOrNull(annotation.InnerText))
            .FirstOrDefault(latex => latex is not null);

    /// <summary>
    /// Reads what MediaWiki writes, and with it Wikipedia: JSON with the source of the formula.
    /// </summary>
    private static string? ReadMediaWikiData(HtmlNode math)
    {
        var data = WebUtility.HtmlDecode(math.GetAttributeValue("data-mw", string.Empty));
        if (data.Length is 0 or > MAX_MEDIA_WIKI_DATA_CHARACTERS)
            return null;

        try
        {
            using var document = JsonDocument.Parse(data, new JsonDocumentOptions { MaxDepth = MAX_MEDIA_WIKI_DATA_DEPTH });
            if (document.RootElement is not { ValueKind: JsonValueKind.Object } root ||
                !root.TryGetProperty("body", out var body) || body.ValueKind is not JsonValueKind.Object ||
                !body.TryGetProperty("extsrc", out var source) || source.ValueKind is not JsonValueKind.String ||
                string.IsNullOrWhiteSpace(source.GetString()))
                return null;

            var isChemistry = root.TryGetProperty("name", out var name) && name.ValueKind is JsonValueKind.String && name.GetString() is "chem" or "ce";
            return isChemistry ? $@"\ce{{{source.GetString()}}}" : source.GetString();
        }
        catch (Exception exception) when (exception is JsonException or InvalidOperationException)
        {
            // A string with half of a character fails only once it is read, with the second kind of exception.
            return null;
        }
    }

    /// <summary>
    /// Reads the text for readers who cannot see the formula. LaTeXML writes LaTeX there, some publishers a sentence.
    /// </summary>
    private static string? ReadAlternativeText(HtmlNode math)
    {
        var text = TextOrNull(math.GetAttributeValue("alttext", string.Empty));
        return text is not null && (math.HasClass("ltx_Math") || text.IndexOfAny(LATEX_SIGNS) >= 0) ? text : null;
    }

    private static string? TextOrNull(string html)
    {
        var text = WebUtility.HtmlDecode(html);
        return string.IsNullOrWhiteSpace(text) ? null : text;
    }
}