using DocumentFormat.OpenXml;

using W = DocumentFormat.OpenXml.Wordprocessing;

namespace AIStudio.Tools.Word;

/// <summary>
/// Writes a table of contents where a template asks for one with the placeholder <c>{{toc}}</c>.
/// </summary>
/// <remarks>
/// The table is a TOC field without a result, as Word inserts one before it lists anything. Word fills it with the
/// headings of the document when it updates the fields, which it offers when it opens the document, see
/// WordSettings.UpdateFieldsOnOpen.
/// </remarks>
internal static class WordTableOfContents
{
    /// <summary>
    /// The instruction of the field: headings of the levels 1 to 3, as links, without page numbers in the web layout,
    /// and also paragraphs whose outline level makes them headings.
    /// </summary>
    private const string INSTRUCTION = " TOC \\o \"1-3\" \\h \\z \\u ";

    /// <summary>
    /// Replaces the runs of a paragraph by a table of contents, keeping its properties and the marks of ranges in it.
    /// </summary>
    /// <param name="paragraph">The paragraph, e.g., the one which held the placeholder.</param>
    public static void Replace(W.Paragraph paragraph)
    {
        var look = paragraph.Elements<W.Run>().FirstOrDefault()?.RunProperties;
        foreach (var child in paragraph.ChildElements.Where(child => child is not W.ParagraphProperties && !WordParagraphText.MarksRange(child)).ToList())
            child.Remove();

        paragraph.Append(
            RunOf(new W.FieldChar { FieldCharType = W.FieldCharValues.Begin }, look),
            RunOf(new W.FieldCode(INSTRUCTION) { Space = SpaceProcessingModeValues.Preserve }, look),
            RunOf(new W.FieldChar { FieldCharType = W.FieldCharValues.Separate }, look),
            RunOf(new W.FieldChar { FieldCharType = W.FieldCharValues.End }, look));
    }

    private static W.Run RunOf(OpenXmlElement content, W.RunProperties? look)
    {
        var run = new W.Run();
        if (look is not null)
            run.Append(look.CloneNode(true));

        run.Append(content);
        return run;
    }
}