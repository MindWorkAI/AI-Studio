using AIStudio.Tools.Word;

using DocumentFormat.OpenXml;
using DocumentFormat.OpenXml.Packaging;

using M = DocumentFormat.OpenXml.Math;
using W = DocumentFormat.OpenXml.Wordprocessing;

namespace AIStudio.Tests.Tools.Word;

/// <summary>
/// Word formulas for the tests, made without Pandoc.
/// </summary>
internal static class TestWordFormulas
{
    /// <summary>
    /// Returns a Word formula for each LaTeX, within the text as well as on a line of its own. It shows the LaTeX.
    /// </summary>
    public static WordFormulas Of(params string[] latex) => new(latex
        .SelectMany(text => new WordFormula[] { new(text, false), new(text, true) })
        .ToDictionary(formula => formula, formula => new M.OfficeMath(new M.Run(new M.Text(formula.Latex)))));

    /// <summary>
    /// The text of a paragraph, with a bar for each line break, a Word formula within the text as [a], and one on a
    /// line of its own as [[a]]. A dot stands for the space without any width which keeps a formula in the text.
    /// </summary>
    public static string ShownIn(OpenXmlElement element) => element switch
    {
        W.Text text => text.Text.Replace('\u200B', '·'),
        W.Break => "|",
        M.Text math => math.Text,
        M.OfficeMath math => $"[{TextOf(math)}]",
        M.Paragraph math => $"[{TextOf(math)}]",

        _ => TextOf(element),
    };

    /// <summary>
    /// The paragraphs of the body, as ShownIn shows them.
    /// </summary>
    public static List<string> ShownParagraphsOf(WordprocessingDocument document) => document.MainDocumentPart!.Document!.Body!.Elements<W.Paragraph>().Select(ShownIn).ToList();

    private static string TextOf(OpenXmlElement element) => string.Concat(element.ChildElements.Select(ShownIn));
}