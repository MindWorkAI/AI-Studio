using DocumentFormat.OpenXml;

namespace AIStudio.Tools.Word;

/// <summary>
/// A short text at a known place of a page which may label a place to fill nearby, e.g., a text box in a header right
/// above a frame of the body.
/// </summary>
/// <param name="Surface">The pages it shows on: the first page, or the pages of a header or footer; see WordTemplateOutlineReader.</param>
/// <param name="Part">The URI of the part which holds it, e.g., of a header.</param>
/// <param name="Box">Where it lies on the page.</param>
/// <param name="Lines">The texts of its paragraphs, empty ones included, so that line i of a label meets line i of a value beside it.</param>
/// <param name="Element">The element of the label, e.g., the content of a text box.</param>
internal sealed record WordOutlineLabel(string Surface, string Part, WordPageBox Box, IReadOnlyList<string> Lines, OpenXmlElement Element)
{
    /// <summary>
    /// The text of the label on one line.
    /// </summary>
    public string Text => string.Join(" ", this.Lines.Select(line => line.Trim()).Where(line => line.Length > 0));
}