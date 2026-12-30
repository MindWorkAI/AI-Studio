using System.Text;
using ReverseMarkdown.Dom;

namespace AIStudio.Tools;

/// <summary>
/// Writes the formulas of converted HTML the way AI Studio and the models write them: between dollar signs.
/// </summary>
/// <remarks>
/// ReverseMarkdown writes \(…\) and \[…\], but a chat typesets a formula within a sentence only between dollar signs. The
/// formulas are replaced in the structure of the document rather than in its text, so no text of a page can pass itself
/// off as one.
/// </remarks>
internal static class MarkdownFormulas
{
    /// <summary>
    /// Replaces every formula of a document by its LaTeX between dollar signs.
    /// </summary>
    /// <param name="document">The converted HTML, which is changed.</param>
    public static void WriteBetweenDollarSigns(MarkdownDocument document)
    {
        foreach (var image in document.Descendants().OfType<MdImage>().ToList())
            WriteCaption(image);

        foreach (var formula in document.Descendants().OfType<MdMath>().ToList())
        {
            // Within a list or a heading, a further line would end it. A section of the page with an ID is a fenced div:
            var mayHaveLines = formula.Display && formula.Ancestors().All(node => node is MdParagraph or MdFencedDiv or MarkdownDocument);
            formula.ReplaceWith(Write(formula, mayHaveLines, IsWithinTable(formula)));
        }
    }

    /// <summary>
    /// Replaces the formulas in the caption of an image, which is written between the brackets of the image.
    /// </summary>
    /// <remarks>
    /// The caption keeps its nodes in a list of its own, where ReplaceWith does not find them.
    /// </remarks>
    private static void WriteCaption(MdImage image)
    {
        if (image.CaptionInlines is not { } caption)
            return;

        var isWithinTable = IsWithinTable(image);
        for (var index = 0; index < caption.Count; index++)
        {
            if (caption[index] is MdMath formula)
            {
                caption[index] = Write(formula, mayHaveLines: false, isWithinTable);
                continue;
            }

            foreach (var formattedFormula in caption[index].Descendants().OfType<MdMath>().ToList())
                formattedFormula.ReplaceWith(Write(formattedFormula, mayHaveLines: false, isWithinTable));
        }
    }

    private static bool IsWithinTable(MdNode node) => node.Ancestors().Any(ancestor => ancestor is MdTable);

    private static MdRawInline Write(MdMath formula, bool mayHaveLines, bool isWithinTable) =>
        new(Write(formula.Literal, formula.Display, mayHaveLines, isWithinTable));

    /// <summary>
    /// Writes a formula between dollar signs.
    /// </summary>
    /// <param name="latex">The LaTeX, without any signs around it.</param>
    /// <param name="isDisplay">Whether the formula stands on a line of its own.</param>
    /// <param name="mayHaveLines">Whether the line breaks may stay.</param>
    /// <param name="isWithinTable">Whether the formula stands in a cell of a table, which a vertical line would end.</param>
    /// <returns>The formula, or an empty text when it holds nothing.</returns>
    private static string Write(string latex, bool isDisplay, bool mayHaveLines, bool isWithinTable)
    {
        var source = latex.ReplaceLineEndings("\n").Trim();
        var result = new StringBuilder(source.Length + 4);
        var isWithinText = false;
        for (var index = 0; index < source.Length; index++)
        {
            switch (source[index])
            {
                // A command keeps the character behind its backslash. At the end, the backslash would take the dollar sign:
                case '\\' when index + 1 < source.Length:
                    index++;
                    result.Append(isWithinTable && source[index] is '|' ? @"\Vert " : $@"\{source[index]}");
                    break;

                case '\\':
                    break;

                // A comment ends with its line, and LaTeX skips the spaces the next one begins with:
                case '%':
                    var lineEnd = source.IndexOf('\n', index);
                    index = lineEnd < 0 ? source.Length : SkipWhitespace(source, lineEnd) - 1;
                    break;

                // A formula within the text of a formula, as in \text{for $x$}:
                case '$':
                    result.Append(isWithinText ? @"\)" : @"\(");
                    isWithinText = !isWithinText;
                    break;

                case '|' when isWithinTable:
                    result.Append(@"\vert ");
                    break;

                // An empty line would end the formula:
                case '\n':
                    index = SkipWhitespace(source, index) - 1;
                    result.Append(mayHaveLines ? '\n' : ' ');
                    break;

                default:
                    result.Append(source[index]);
                    break;
            }
        }

        var written = result.ToString().Trim();
        if (written.Length is 0)
            return string.Empty;

        return isDisplay ? $"$${written}$$" : $"${written}$";
    }

    private static int SkipWhitespace(string text, int index)
    {
        while (index < text.Length && char.IsWhiteSpace(text[index]))
            index++;

        return index;
    }
}