using Markdig.Extensions.Mathematics;
using Markdig.Extensions.Tables;
using Markdig.Syntax;
using Markdig.Syntax.Inlines;

namespace AIStudio.Tools.Word;

/// <summary>
/// A formula of a Markdown text which goes into a Word document.
/// </summary>
/// <param name="Latex">The LaTeX of the formula, without the dollars around it.</param>
/// <param name="IsOnItsOwnLine">Whether the formula stands on a line of its own, where Word sets, e.g., the limits of
/// a sum above and below its sign rather than next to it.</param>
internal sealed record WordFormula(string Latex, bool IsOnItsOwnLine)
{
    /// <summary>
    /// The formula as Markdown writes it, for a place which takes nothing but text.
    /// </summary>
    public string Markdown => this.IsOnItsOwnLine ? $"$${this.Latex}$$" : $"${this.Latex}$";

    /// <summary>
    /// Reads a formula which a line of the text holds.
    /// </summary>
    /// <remarks>
    /// A formula between two dollars gets a line of its own only when nothing else stands on its line. In a cell of a
    /// table, it stays within the text, so that it follows the alignment of its column.
    /// </remarks>
    /// <param name="math">The formula.</param>
    public static WordFormula Of(MathInline math) => new(math.Content.ToString().Trim(), math.DelimiterCount > 1
        && math.Parent is { Parent: null, ParentBlock: ParagraphBlock { Parent: not TableCell } }
        && math.PreviousSibling is null or LineBreakInline
        && math.NextSibling is null or LineBreakInline);

    /// <summary>
    /// Reads a formula which is a block of the text.
    /// </summary>
    /// <param name="math">The formula.</param>
    public static WordFormula Of(MathBlock math) => new(math.Lines.ToString().Trim(), true);
}