using System.Text;

using DocumentFormat.OpenXml;

using W = DocumentFormat.OpenXml.Wordprocessing;

namespace AIStudio.Tools.Word;

/// <summary>
/// Reads the text of a part of a Word document the way a reader sees it.
/// </summary>
/// <remarks>
/// Hidden text, i.e., runs marked as vanished, is left out: nobody sees it in the template, so nothing a model reads
/// should come from it, least of all instructions somebody hid there. So are the instructions of fields, deleted
/// text, and the text of text boxes within the part, which float elsewhere on the page.
/// </remarks>
internal static class WordOutlineText
{
    /// <summary>
    /// Returns the visible text of an element, its paragraphs separated by line breaks.
    /// </summary>
    /// <param name="element">The element, e.g., a paragraph, a cell, or the content of a text box.</param>
    /// <returns>The text.</returns>
    public static string Of(OpenXmlElement element)
    {
        if (element is W.Paragraph paragraph)
            return OfParagraph(paragraph);

        var text = new StringBuilder();
        var paragraphs = element is W.TextBoxContent
            ? element.Descendants<W.Paragraph>().Where(candidate => candidate.Ancestors<W.TextBoxContent>().First() == element)
            : element.OwnDescendants<W.Paragraph>();

        var isFirst = true;
        foreach (var part in paragraphs)
        {
            if (!isFirst)
                text.Append('\n');

            text.Append(OfParagraph(part));
            isFirst = false;
        }

        if (isFirst)
            AppendRuns(element, text, null, null);

        return text.ToString();
    }

    /// <summary>
    /// Returns the visible text of a paragraph.
    /// </summary>
    public static string OfParagraph(W.Paragraph paragraph)
    {
        var text = new StringBuilder();
        AppendRuns(paragraph, text, null, null);
        return text.ToString();
    }

    /// <summary>
    /// Returns the visible text of a paragraph between two of its elements, e.g., the start and the end of a bookmark.
    /// </summary>
    /// <param name="paragraph">The paragraph.</param>
    /// <param name="start">The element after which the text starts; null for the start of the paragraph.</param>
    /// <param name="end">The element before which the text ends; null for the end of the paragraph.</param>
    /// <returns>The text.</returns>
    public static string Between(W.Paragraph paragraph, OpenXmlElement? start, OpenXmlElement? end)
    {
        var text = new StringBuilder();
        AppendRuns(paragraph, text, start, end);
        return text.ToString();
    }

    /// <summary>
    /// Returns the visible text of a paragraph before one of its elements, since the field or content control before it.
    /// </summary>
    /// <remarks>
    /// The text which labels a value in a line, e.g., "Priority:" before a list, starts after the value before it.
    /// The results of fields and the content of content controls are values, so they never count.
    /// </remarks>
    /// <param name="paragraph">The paragraph.</param>
    /// <param name="element">The element before which the text ends, e.g., the run which begins a field.</param>
    /// <returns>The text.</returns>
    public static string Before(W.Paragraph paragraph, OpenXmlElement element)
    {
        var text = new StringBuilder();
        var depth = 0;
        foreach (var descendant in paragraph.OwnDescendants<OpenXmlElement>())
        {
            if (descendant == element)
                break;

            switch (descendant)
            {
                case W.SdtRun or W.SimpleField:
                    text.Clear();
                    continue;

                case W.FieldChar { FieldCharType.Value: var type } when type == W.FieldCharValues.Begin:
                    depth++;
                    continue;

                case W.FieldChar { FieldCharType.Value: var type } when type == W.FieldCharValues.End:
                    depth = Math.Max(0, depth - 1);
                    if (depth is 0)
                        text.Clear();

                    continue;
            }

            if (depth > 0 || descendant.Ancestors<W.SdtRun>().Any() || descendant.Ancestors<W.SimpleField>().Any() || descendant.Ancestors<W.Run>().FirstOrDefault() is not { } run || IsHidden(run))
                continue;

            switch (descendant)
            {
                case W.Text part:
                    text.Append(part.Text);
                    break;

                case W.TabChar or W.PositionalTab:
                    text.Append('\t');
                    break;

                case W.Break or W.CarriageReturn:
                    text.Append('\n');
                    break;
            }
        }

        return text.ToString();
    }

    /// <summary>
    /// Determines whether a run is hidden from the reader.
    /// </summary>
    public static bool IsHidden(W.Run run) => run.RunProperties is { } properties && (properties.Vanish.IsOn || properties.SpecVanish.IsOn);

    /// <summary>
    /// Shortens a text for an outline, on one line.
    /// </summary>
    /// <param name="text">The text.</param>
    /// <param name="maxLength">How many characters it keeps at most, an ellipsis included.</param>
    /// <returns>The text without leading and trailing white space, with its line breaks as slashes; null when it is empty.</returns>
    public static string? Shorten(string text, int maxLength)
    {
        var line = string.Join(" / ", text.Split('\n').Select(part => part.Trim()).Where(part => part.Length > 0));
        if (line.Length is 0)
            return null;

        return line.Length <= maxLength ? line : $"{line[..(maxLength - 1)].TrimEnd()}…";
    }

    /// <summary>
    /// Appends the visible text of the runs of an element, optionally only between two of its elements.
    /// </summary>
    private static void AppendRuns(OpenXmlElement element, StringBuilder text, OpenXmlElement? start, OpenXmlElement? end)
    {
        var isInside = start is null;
        foreach (var descendant in element.OwnDescendants<OpenXmlElement>())
        {
            if (descendant == start)
            {
                isInside = true;
                continue;
            }

            if (descendant == end)
                return;

            if (!isInside || descendant.Ancestors<W.Run>().FirstOrDefault() is not { } run || IsHidden(run))
                continue;

            switch (descendant)
            {
                case W.Text part:
                    text.Append(part.Text);
                    break;

                case W.TabChar or W.PositionalTab:
                    text.Append('\t');
                    break;

                case W.Break { Type.Value: var type } when type == W.BreakValues.Page || type == W.BreakValues.Column:
                    text.Append(' ');
                    break;

                case W.Break or W.CarriageReturn:
                    text.Append('\n');
                    break;

                case W.NoBreakHyphen:
                    text.Append('-');
                    break;
            }
        }
    }
}