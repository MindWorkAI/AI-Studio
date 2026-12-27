using DocumentFormat.OpenXml;

using W = DocumentFormat.OpenXml.Wordprocessing;

namespace AIStudio.Tools.Word;

/// <summary>
/// The headings of the content which the running heads of a Word template show, i.e., the placeholders
/// <c>{{chapter.title}}</c> and <c>{{section.title}}</c>.
/// </summary>
/// <remarks>
/// A running head is a field STYLEREF, which shows the text of the nearest paragraph in the heading style of its
/// level: in a header or a footer, the one on its page, which Word finds again whenever it lays out the pages; in the
/// text, the one before it. Until Word updates the field, it shows the first heading of its level in the content. The
/// chapters of the content are the headings below the one it starts with, as for the title of a document, see
/// WordHeadingLevels: a novel with its title as the first heading has its chapters on the second level.
/// </remarks>
/// <param name="ChapterLevel">The heading level of Word on which the chapters of the content stand, from 1 on; its sections stand one level below.</param>
/// <param name="Chapter">The text of the first heading of a chapter; null when the content has none, so that the running head stays empty, since Word would show an error.</param>
/// <param name="Section">The text of the first heading of a section; null when the content has none.</param>
internal sealed record WordRunningHeads(int ChapterLevel, string? Chapter, string? Section)
{
    /// <summary>
    /// The running heads of a content without headings: they stay empty.
    /// </summary>
    public static readonly WordRunningHeads NONE = new(1, null, null);

    /// <summary>
    /// Reads the running heads from the converted content.
    /// </summary>
    /// <param name="elements">The paragraphs and tables of the content, as the converter wrote them.</param>
    /// <param name="styles">The styles of the document, which name the heading styles.</param>
    /// <param name="headingLevels">The heading levels of the content.</param>
    /// <param name="topHeadingLevel">The heading level of the content which became the first one of the document.</param>
    /// <returns>The running heads.</returns>
    public static WordRunningHeads Of(IEnumerable<OpenXmlElement> elements, WordStyles styles, WordHeadingLevels headingLevels, int topHeadingLevel)
    {
        var chapterLevel = Math.Max(1, headingLevels.TopLevelBelowTitle - topHeadingLevel + 1);
        var paragraphs = elements.SelectMany(element => element is W.Paragraph paragraph ? [paragraph] : element.Descendants<W.Paragraph>()).ToList();
        return new WordRunningHeads(chapterLevel, FirstHeadingOf(paragraphs, styles, chapterLevel), FirstHeadingOf(paragraphs, styles, chapterLevel + 1));
    }

    private static string? FirstHeadingOf(List<W.Paragraph> paragraphs, WordStyles styles, int level)
    {
        if (styles.FindHeading(level) is not { } styleId)
            return null;

        return paragraphs.Where(paragraph => paragraph.ParagraphProperties?.ParagraphStyleId?.Val?.Value == styleId).Select(paragraph => WordFormulas.TextOf(paragraph).Trim()).FirstOrDefault(text => text.Length > 0);
    }
}