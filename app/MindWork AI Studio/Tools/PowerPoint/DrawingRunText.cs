using AIStudio.Tools.OpenXml;

using DocumentFormat.OpenXml;

using A = DocumentFormat.OpenXml.Drawing;

namespace AIStudio.Tools.PowerPoint;

/// <summary>
/// Reads the plain text of the runs of a paragraph of a slide, a layout, or a master, see RunText.
/// </summary>
/// <remarks>
/// Only the text of runs counts; a line break and a field, e.g., the number of a slide, become boundaries.
/// </remarks>
internal static class DrawingRunText
{
    /// <summary>
    /// Returns the plain text of the runs of a paragraph.
    /// </summary>
    public static RunText Of(A.Paragraph paragraph)
    {
        var text = new RunText();
        foreach (var child in paragraph.ChildElements)
        {
            switch (child)
            {
                case A.Run { Text: { } element }:
                    text.Add(element);
                    break;

                case A.ParagraphProperties or A.EndParagraphRunProperties:
                    break;

                default:
                    text.AddBoundary();
                    break;
            }
        }

        return text;
    }

    /// <summary>
    /// Replaces a range of the plain text of a paragraph by new runs, see RunText.Replace.
    /// </summary>
    /// <param name="text">The plain text of the paragraph, read right before; it stays valid for the text before the range only.</param>
    /// <param name="start">Where the range starts.</param>
    /// <param name="length">How many characters it takes.</param>
    /// <param name="newRuns">Makes the new runs and line breaks from the run where the range starts; none to remove the range.</param>
    /// <returns>Whether the range lay within the plain text, so that it could be replaced.</returns>
    public static bool Replace(RunText text, int start, int length, Func<A.Run, IReadOnlyList<OpenXmlElement>> newRuns) => text.Replace(start, length, run => newRuns((A.Run)run));
}