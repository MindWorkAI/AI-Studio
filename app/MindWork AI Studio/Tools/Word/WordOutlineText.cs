using System.Runtime.CompilerServices;
using System.Text;

using DocumentFormat.OpenXml;
using DocumentFormat.OpenXml.Packaging;

using W = DocumentFormat.OpenXml.Wordprocessing;

namespace AIStudio.Tools.Word;

/// <summary>
/// Reads the text of a part of a Word document the way a reader sees it.
/// </summary>
/// <remarks>
/// Hidden text, i.e., runs marked as vanished, also through a style, is left out: nobody sees it in the template, so
/// nothing a model reads should come from it, least of all instructions somebody hid there. So are the instructions of
/// fields, text which tracked changes deleted or moved away, and the text of text boxes within the part, which float
/// elsewhere on the page.
/// </remarks>
internal static class WordOutlineText
{
    /// <summary>
    /// Which styles hide text, for each document whose runs were checked, as long as its DOM lives.
    /// </summary>
    private static readonly ConditionalWeakTable<W.Styles, HidingStyles> HIDING_STYLES = new();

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
    /// Determines whether a run is hidden from the reader: hidden text, or text which tracked changes deleted or moved away.
    /// </summary>
    /// <remarks>
    /// The nearest statement about hidden text wins: the properties of the run, then its character style, then the style
    /// of its paragraph, each with the styles it is based on. The styles of a document are read once; those which AI
    /// Studio adds while writing hide no text.
    /// </remarks>
    public static bool IsHidden(W.Run run)
    {
        if (run.Ancestors<OpenXmlElement>().Any(ancestor => ancestor is W.MoveFromRun or W.DeletedRun))
            return true;

        var properties = run.RunProperties;
        if (properties is not null && (properties.SpecVanish.IsOn || properties.Vanish is not null))
            return properties.SpecVanish.IsOn || properties.Vanish.IsOn;

        if (StylesOf(run) is not { } styles)
            return false;

        if (properties?.RunStyle?.Val?.Value is { } characterStyle && styles.Hides(characterStyle) is { } hiddenByCharacterStyle)
            return hiddenByCharacterStyle;

        return (run.Ancestors<W.Paragraph>().FirstOrDefault()?.ParagraphProperties?.ParagraphStyleId?.Val?.Value ?? styles.DefaultParagraphStyle) is { } paragraphStyle
            && styles.Hides(paragraphStyle) is true;
    }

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

        if (line.Length <= maxLength)
            return line;

        // A character beyond the basic plane, e.g., an emoji, takes two chars, which stay together:
        var length = maxLength - 1;
        if (length > 0 && char.IsHighSurrogate(line[length - 1]))
            length--;

        return $"{line[..length].TrimEnd()}…";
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

    /// <summary>
    /// Returns which styles of the document of an element hide text; null for an element outside a document.
    /// </summary>
    private static HidingStyles? StylesOf(OpenXmlElement element) =>
        element.Ancestors<OpenXmlPartRootElement>().FirstOrDefault()?.OpenXmlPart?.OpenXmlPackage is WordprocessingDocument { MainDocumentPart.StyleDefinitionsPart.Styles: { } styles }
            ? HIDING_STYLES.GetValue(styles, HidingStyles.Of)
            : null;

    /// <summary>
    /// Which styles of a document hide text, and which paragraph style a paragraph without a style of its own takes.
    /// </summary>
    /// <param name="HidingByStyle">Whether a style hides text, by its ID, for every style which says so itself or through the styles it is based on.</param>
    /// <param name="DefaultParagraphStyle">The ID of the default paragraph style; null for none.</param>
    private sealed record HidingStyles(IReadOnlyDictionary<string, bool> HidingByStyle, string? DefaultParagraphStyle)
    {
        /// <summary>
        /// Whether a style hides text; null when neither it nor a style it is based on says so.
        /// </summary>
        public bool? Hides(string styleId) => this.HidingByStyle.TryGetValue(styleId, out var hides) ? hides : null;

        /// <summary>
        /// Reads which styles hide text.
        /// </summary>
        public static HidingStyles Of(W.Styles styles)
        {
            var stylesById = new Dictionary<string, W.Style>(StringComparer.Ordinal);
            foreach (var style in styles.Elements<W.Style>())
                if (style.StyleId?.Value is { } id)
                    stylesById.TryAdd(id, style);

            var hidingByStyle = new Dictionary<string, bool>(StringComparer.Ordinal);
            foreach (var id in stylesById.Keys)
            {
                var seen = new HashSet<string>(StringComparer.Ordinal);
                var current = id;
                while (seen.Add(current) && stylesById.TryGetValue(current, out var style))
                {
                    if (style.StyleRunProperties is { } properties && (properties.SpecVanish.IsOn || properties.Vanish is not null))
                    {
                        hidingByStyle[id] = properties.SpecVanish.IsOn || properties.Vanish.IsOn;
                        break;
                    }

                    if (style.BasedOn?.Val?.Value is not { } basedOn)
                        break;

                    current = basedOn;
                }
            }

            var defaultParagraphStyle = stylesById.Values.FirstOrDefault(style => style.StyleType is "paragraph" && style.Default?.Value is true)?.StyleId?.Value;
            return new(hidingByStyle, defaultParagraphStyle);
        }
    }
}