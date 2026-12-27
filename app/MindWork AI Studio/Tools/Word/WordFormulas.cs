using System.Diagnostics.CodeAnalysis;

using DocumentFormat.OpenXml;

using M = DocumentFormat.OpenXml.Math;

namespace AIStudio.Tools.Word;

/// <summary>
/// The formulas of an export as Word formulas, which the writer puts in place of their LaTeX.
/// </summary>
/// <param name="converted">The Word formulas. A formula which is missing here stays LaTeX in the document.</param>
internal sealed class WordFormulas(IReadOnlyDictionary<WordFormula, M.OfficeMath> converted)
{
    /// <summary>
    /// No Word formula at all, so that every formula stays LaTeX.
    /// </summary>
    public static readonly WordFormulas NONE = new(new Dictionary<WordFormula, M.OfficeMath>());

    /// <summary>
    /// Whether a formula becomes a Word formula.
    /// </summary>
    public bool Contains(WordFormula formula) => converted.ContainsKey(formula);

    /// <summary>
    /// Returns the Word formula of a formula, a copy of its own for each place, since an element has only one parent.
    /// </summary>
    /// <param name="formula">The formula.</param>
    /// <param name="math">The Word formula, which remembers its LaTeX, see TextOf.</param>
    /// <returns>Whether the formula becomes a Word formula.</returns>
    public bool TryGet(WordFormula formula, [NotNullWhen(true)] out M.OfficeMath? math)
    {
        math = null;
        if (!converted.TryGetValue(formula, out var original))
            return false;

        math = (M.OfficeMath)original.CloneNode(true);
        math.AddAnnotation(formula);
        return true;
    }

    /// <summary>
    /// Returns the text of an element as its InnerText does, but with the LaTeX of its formulas: the letters of a Word
    /// formula alone say something else, e.g., "mc2" for a square.
    /// </summary>
    /// <param name="element">The element, e.g., a heading which the writer wrote.</param>
    public static string TextOf(OpenXmlElement element) => element switch
    {
        M.OfficeMath math when math.Annotation<WordFormula>() is { } formula => formula.Markdown,
        { HasChildren: true } => string.Concat(element.ChildElements.Select(TextOf)),

        _ => element.InnerText,
    };
}