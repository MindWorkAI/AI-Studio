using AIStudio.Tools.OpenXml;

using DocumentFormat.OpenXml;

using W = DocumentFormat.OpenXml.Wordprocessing;

namespace AIStudio.Tools.Word;

/// <summary>
/// Reads the plain text of the runs of a Word paragraph, see RunText.
/// </summary>
/// <remarks>
/// Only runs which are children of the paragraph itself count, and of them only the visible text outside fields:
/// hidden text, the instructions and results of fields, and the text of links, content controls, and tracked changes
/// become boundaries. Marks of ranges, such as bookmarks, comments, and the marks of the spell checker, take no place.
/// </remarks>
internal static class WordRunText
{
    /// <summary>
    /// Returns the plain text of the runs of a paragraph.
    /// </summary>
    public static RunText Of(W.Paragraph paragraph)
    {
        var text = new RunText();
        var fieldDepth = 0;
        foreach (var child in paragraph.ChildElements)
        {
            if (child is W.Run run)
            {
                var isHidden = WordOutlineText.IsHidden(run);
                foreach (var part in run.ChildElements)
                {
                    switch (part)
                    {
                        case W.RunProperties or W.LastRenderedPageBreak:
                            break;

                        case W.FieldChar fieldChar:
                            if (fieldChar.FieldCharType?.Value == W.FieldCharValues.Begin)
                                fieldDepth++;
                            else if (fieldChar.FieldCharType?.Value == W.FieldCharValues.End && fieldDepth > 0)
                                fieldDepth--;

                            text.AddBoundary();
                            break;

                        case W.Text element when !isHidden && fieldDepth is 0:
                            text.Add(element);
                            break;

                        default:
                            text.AddBoundary();
                            break;
                    }
                }

                continue;
            }

            if (!MarksRange(child))
                text.AddBoundary();
        }

        return text;
    }

    private static bool MarksRange(OpenXmlElement element) => element is W.ParagraphProperties or W.BookmarkStart or W.BookmarkEnd or W.ProofError or W.PermStart or W.PermEnd or W.CommentRangeStart or W.CommentRangeEnd or W.MoveFromRangeStart or W.MoveFromRangeEnd or W.MoveToRangeStart or W.MoveToRangeEnd;
}