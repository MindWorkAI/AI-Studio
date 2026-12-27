using DocumentFormat.OpenXml;

namespace AIStudio.Tools.OpenXml;

/// <summary>
/// A text element of a run within the text of a paragraph, see RunText.
/// </summary>
/// <param name="Element">The text element, e.g., <c>w:t</c> in Word or <c>a:t</c> in PowerPoint.</param>
/// <param name="Start">Where its text starts within the text of the paragraph.</param>
internal readonly record struct RunTextPiece(OpenXmlLeafTextElement Element, int Start)
{
    /// <summary>
    /// Where its text ends within the text of the paragraph.
    /// </summary>
    public int End => this.Start + this.Element.Text.Length;
}