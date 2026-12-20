using DocumentFormat.OpenXml;

using W = DocumentFormat.OpenXml.Wordprocessing;

namespace AIStudio.Tools.Word;

/// <summary>
/// Replaces the text of paragraphs of a Word template, line by line, and keeps what else they hold.
/// </summary>
/// <remarks>
/// A paragraph keeps its properties, the marks of ranges, e.g., of bookmarks and comments, the shapes anchored in it,
/// and content controls, which are slots of their own. A mark which starts a range stays before the new text, one
/// which ends a range follows it, so that a bookmark around the paragraphs still covers them.
/// </remarks>
internal static class WordParagraphText
{
    /// <summary>
    /// Writes lines of text into paragraphs: line i into paragraph i.
    /// </summary>
    /// <remarks>
    /// Further lines go into new paragraphs after the last one, with its properties. The marks of ranges which end
    /// there, and the end of its section, move to the new last paragraph. Paragraphs left over stay empty when
    /// keepsParagraphs is true, e.g., the lines of a frame, which keep its height; otherwise they go, and what they
    /// held besides their text moves to the last paragraph which stays. A paragraph which ends a section always stays.
    /// </remarks>
    /// <param name="paragraphs">The paragraphs, in their order.</param>
    /// <param name="lines">The lines; at least one.</param>
    /// <param name="look">The run properties of the new text; null for none.</param>
    /// <param name="keepsParagraphs">Whether paragraphs left over stay empty rather than go.</param>
    public static void Replace(IReadOnlyList<W.Paragraph> paragraphs, IReadOnlyList<string> lines, W.RunProperties? look, bool keepsParagraphs)
    {
        for (var index = 0; index < paragraphs.Count; index++)
            Clear(paragraphs[index]);

        for (var index = 0; index < Math.Min(paragraphs.Count, lines.Count); index++)
            Write(paragraphs[index], lines[index], look);

        var last = paragraphs[Math.Min(paragraphs.Count, lines.Count) - 1];
        if (lines.Count > paragraphs.Count)
        {
            var newLast = last;
            for (var index = paragraphs.Count; index < lines.Count; index++)
            {
                var paragraph = new W.Paragraph();
                if (last.ParagraphProperties is { } properties)
                {
                    var copy = (W.ParagraphProperties)properties.CloneNode(true);
                    copy.RemoveAllChildren<W.SectionProperties>();
                    paragraph.Append(copy);
                }

                Write(paragraph, lines[index], look);
                newLast = newLast.InsertAfterSelf(paragraph);
            }

            MoveEnds(last, newLast);
            return;
        }

        if (keepsParagraphs)
            return;

        foreach (var leftOver in paragraphs.Skip(lines.Count).Where(paragraph => paragraph.ParagraphProperties?.SectionProperties is null))
        {
            foreach (var kept in leftOver.ChildElements.Where(child => child is not W.ParagraphProperties).ToList())
            {
                kept.Remove();
                last.Append(kept);
            }

            leftOver.Remove();
        }
    }

    /// <summary>
    /// Whether an element ends a range, e.g., the end of a bookmark.
    /// </summary>
    public static bool EndsRange(OpenXmlElement element) => element is W.BookmarkEnd or W.CommentRangeEnd or W.PermEnd;

    /// <summary>
    /// Whether an element marks a range, e.g., the start or the end of a bookmark, which stays where the text it marks goes.
    /// </summary>
    public static bool MarksRange(OpenXmlElement element) => element is W.BookmarkStart or W.CommentRangeStart or W.PermStart || EndsRange(element);

    /// <summary>
    /// Removes the text of a paragraph, and keeps its properties, the marks of ranges, anchored shapes, and content controls.
    /// </summary>
    private static void Clear(W.Paragraph paragraph)
    {
        foreach (var child in paragraph.ChildElements.Where(child => child is not (W.ParagraphProperties or W.SdtRun) && !MarksRange(child) && !HoldsShape(child)).ToList())
            child.Remove();
    }

    /// <summary>
    /// Writes a line into a cleared paragraph: after the marks which start ranges, before those which end them.
    /// </summary>
    private static void Write(W.Paragraph paragraph, string line, W.RunProperties? look)
    {
        if (line.Length is 0)
            return;

        var run = WordSlotText.RunOf(line, look);
        if (paragraph.ChildElements.FirstOrDefault(EndsRange) is { } end)
            end.InsertBeforeSelf(run);
        else
            paragraph.Append(run);
    }

    /// <summary>
    /// Moves the marks which end ranges, and the end of the section, from a paragraph to another one after it.
    /// </summary>
    private static void MoveEnds(W.Paragraph from, W.Paragraph to)
    {
        foreach (var end in from.ChildElements.Where(EndsRange).ToList())
        {
            end.Remove();
            to.Append(end);
        }

        if (from.ParagraphProperties?.SectionProperties is not { } section)
            return;

        section.Remove();
        var properties = to.ParagraphProperties ?? to.PrependChild(new W.ParagraphProperties());
        if (properties.GetFirstChild<W.ParagraphPropertiesChange>() is { } change)
            change.InsertBeforeSelf(section);
        else
            properties.Append(section);
    }

    private static bool HoldsShape(OpenXmlElement element) => element is W.Run run && run.ChildElements.Any(child => child is W.Drawing or W.Picture or W.EmbeddedObject or AlternateContent);
}