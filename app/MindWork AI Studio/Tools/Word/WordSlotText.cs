using AIStudio.Tools.OpenXml;

using DocumentFormat.OpenXml;
using DocumentFormat.OpenXml.Packaging;

using W = DocumentFormat.OpenXml.Wordprocessing;

namespace AIStudio.Tools.Word;

/// <summary>
/// Writes the text of a slot of a Word template, with the look of the text it replaces.
/// </summary>
/// <remarks>
/// A filled slot looks like the sample text of the template: it takes the run properties of the first visible run
/// of the slot, or else those of the mark of its paragraph. It leaves out what only belongs to the sample: hidden
/// text, the style Word gives the placeholder text of content controls, a highlight, and the marks of tracked changes.
/// </remarks>
internal static class WordSlotText
{
    /// <summary>
    /// The name of the character style of the placeholder text of content controls, as Word names it in every language.
    /// </summary>
    private const string PLACEHOLDER_STYLE = "Placeholder Text";

    /// <summary>
    /// Returns the IDs of the character styles which mark placeholder text, found by their name.
    /// </summary>
    /// <param name="mainPart">The main part of the document.</param>
    /// <returns>The IDs.</returns>
    public static HashSet<string> PlaceholderStyleIdsOf(MainDocumentPart mainPart) => (mainPart.StyleDefinitionsPart?.Styles?.Elements<W.Style>() ?? [])
        .Where(style => style.StyleType is "character" && string.Equals(style.StyleName?.Val?.Value, PLACEHOLDER_STYLE, StringComparison.OrdinalIgnoreCase))
        .Select(style => style.StyleId?.Value)
        .OfType<string>()
        .ToHashSet(StringComparer.Ordinal);

    /// <summary>
    /// Returns the look of new text: the run properties of the first visible run with text, or else of the first run
    /// with properties, e.g., the one which begins a field, or else those of the mark of the paragraph, without what
    /// only belongs to the sample.
    /// </summary>
    /// <param name="runs">The runs of the sample, in their order.</param>
    /// <param name="paragraph">The paragraph of the slot; null when there is none.</param>
    /// <param name="placeholderStyleIds">The IDs of the styles of placeholder text, see PlaceholderStyleIdsOf.</param>
    /// <returns>The run properties; null when the new text takes the look of its paragraph alone.</returns>
    public static W.RunProperties? LookOf(IEnumerable<W.Run> runs, W.Paragraph? paragraph, IReadOnlySet<string> placeholderStyleIds)
    {
        var visible = runs.Where(run => !WordOutlineText.IsHidden(run)).ToList();
        var sample = visible.FirstOrDefault(run => run.ChildElements.Any(child => child is W.Text or W.TabChar or W.SymbolChar)) ?? visible.FirstOrDefault(run => run.RunProperties is not null);
        if (sample?.RunProperties is { } properties)
            return Cleaned(properties.ChildElements, placeholderStyleIds);

        return paragraph?.ParagraphProperties?.ParagraphMarkRunProperties is { } mark ? Cleaned(mark.ChildElements, placeholderStyleIds) : null;
    }

    /// <summary>
    /// Returns the look of the run properties a content control states for its content, without what only belongs to the sample.
    /// </summary>
    /// <param name="properties">The run properties of the control; null when it states none.</param>
    /// <param name="placeholderStyleIds">The IDs of the styles of placeholder text, see PlaceholderStyleIdsOf.</param>
    /// <returns>The run properties; null when the control states none.</returns>
    public static W.RunProperties? LookOf(W.RunProperties? properties, IReadOnlySet<string> placeholderStyleIds) => properties is null ? null : Cleaned(properties.ChildElements, placeholderStyleIds);

    /// <summary>
    /// Returns a run which shows a text: its lines separated by line breaks, its tabs as tab characters.
    /// </summary>
    /// <param name="text">The text; its lines end with LF.</param>
    /// <param name="look">The run properties; null for none.</param>
    /// <returns>The run.</returns>
    public static W.Run RunOf(string text, W.RunProperties? look)
    {
        var run = new W.Run();
        if (look is not null)
            run.Append(look.CloneNode(true));

        var lines = OpenXmlText.XmlSafe(text).Split('\n');
        for (var line = 0; line < lines.Length; line++)
        {
            if (line > 0)
                run.Append(new W.Break());

            var parts = lines[line].Split('\t');
            for (var part = 0; part < parts.Length; part++)
            {
                if (part > 0)
                    run.Append(new W.TabChar());

                if (parts[part].Length > 0)
                    run.Append(new W.Text(parts[part]) { Space = SpaceProcessingModeValues.Preserve });
            }
        }

        return run;
    }

    /// <summary>
    /// Returns a copy of run properties without hidden text, the style of placeholder text, a highlight, and the marks
    /// of tracked changes, which a mark of a paragraph carries as well.
    /// </summary>
    private static W.RunProperties? Cleaned(IEnumerable<OpenXmlElement> children, IReadOnlySet<string> placeholderStyleIds)
    {
        var kept = children
            .Where(child => child is not (W.Vanish or W.SpecVanish or W.Highlight or W.RunPropertiesChange or W.Inserted or W.Deleted or W.MoveFrom or W.MoveTo or W.ParagraphMarkRunPropertiesChange))
            .Where(child => child is not W.RunStyle style || style.Val?.Value is not { } id || !placeholderStyleIds.Contains(id))
            .Select(child => child.CloneNode(true))
            .ToList();

        return kept.Count is 0 ? null : new W.RunProperties(kept);
    }
}