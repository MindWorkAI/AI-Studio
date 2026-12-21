using AIStudio.Tools.TemplatePlaceholders;

using DocumentFormat.OpenXml;
using DocumentFormat.OpenXml.Packaging;

using A = DocumentFormat.OpenXml.Drawing;
using P = DocumentFormat.OpenXml.Presentation;

namespace AIStudio.Tools.PowerPoint;

/// <summary>
/// Fills the placeholders of AI Studio which the slides of a presentation show, e.g., <c>{{project.name}}</c> in a text
/// box of its slide master, see PresentationPlaceholders.
/// </summary>
/// <remarks>
/// <para>
/// A value takes the look of the run where its placeholder starts, and its lines become line breaks within the
/// paragraph. A list shows its entries separated by commas within a sentence, and one per line alone in its paragraph.
/// </para>
/// <para>
/// A placeholder without a value goes: a slide is shown rather than filled in, so the marker would show in the slide
/// show. A name the catalog does not know, and a placeholder no slide can take, stay where they are, so that the check
/// of the template can report them. The prompt texts of the placeholders of PowerPoint stay as well, since no slide
/// shows them.
/// </para>
/// </remarks>
internal static class PresentationPlaceholderFilling
{
    /// <summary>
    /// Fills the placeholders in the shapes of the slide masters and slide layouts which are no placeholders of
    /// PowerPoint, and in all text of the given slides.
    /// </summary>
    /// <param name="presentationPart">The presentation, with its slide masters and slide layouts.</param>
    /// <param name="slideParts">The slides whose text may hold placeholders, i.e., the slides of the template which the presentation keeps.</param>
    /// <param name="values">The texts of the placeholders, by their names as the catalog spells them.</param>
    /// <param name="unfilled">Learns the name of each placeholder which got no value and therefore went, once.</param>
    public static void Fill(PresentationPart presentationPart, IEnumerable<SlidePart> slideParts, IReadOnlyDictionary<string, string> values, ICollection<string> unfilled)
    {
        foreach (var masterPart in presentationPart.SlideMasterParts)
        {
            FillShapes(masterPart.SlideMaster?.CommonSlideData, false, values, unfilled);
            foreach (var layoutPart in masterPart.SlideLayoutParts)
                FillShapes(layoutPart.SlideLayout?.CommonSlideData, false, values, unfilled);
        }

        foreach (var slidePart in slideParts)
            FillShapes(slidePart.Slide?.CommonSlideData, true, values, unfilled);
    }

    /// <summary>
    /// Fills the placeholders of a plain text, e.g., of the footer the user wrote.
    /// </summary>
    /// <param name="text">The text, whose lines become paragraphs.</param>
    /// <param name="values">The texts of the placeholders, by their names as the catalog spells them.</param>
    /// <param name="unfilled">Learns the name of each placeholder which got no value and therefore went, once.</param>
    /// <returns>The text with its placeholders filled.</returns>
    public static string FillText(string text, IReadOnlyDictionary<string, string> values, ICollection<string> unfilled)
    {
        if (!text.Contains("{{", StringComparison.Ordinal))
            return text;

        var filled = text;
        var markers = PlaceholderMarkers.Find(text);
        for (var index = markers.Count - 1; index >= 0; index--)
        {
            var marker = markers[index];
            if (marker.Placeholder is not { } placeholder || !PresentationPlaceholders.IsSupported(placeholder))
                continue;

            var isAlone = IsAlone(text, marker);
            filled = string.Concat(filled.AsSpan(0, marker.Start), ShownValueOf(placeholder, isAlone, values, unfilled), filled.AsSpan(marker.End));
        }

        return filled;
    }

    private static void FillShapes(P.CommonSlideData? commonSlideData, bool withPlaceholders, IReadOnlyDictionary<string, string> values, ICollection<string> unfilled)
    {
        foreach (var paragraph in commonSlideData?.ShapeTree?.Descendants<A.Paragraph>().ToList() ?? [])
        {
            if (withPlaceholders || !PresentationPlaceholders.IsInPlaceholder(paragraph))
                FillParagraph(paragraph, values, unfilled);
        }
    }

    /// <summary>
    /// Fills the placeholders of a paragraph, from the last to the first.
    /// </summary>
    private static void FillParagraph(A.Paragraph paragraph, IReadOnlyDictionary<string, string> values, ICollection<string> unfilled)
    {
        var text = DrawingRunText.Of(paragraph);
        var plainText = text.Text;
        if (!plainText.Contains("{{", StringComparison.Ordinal))
            return;

        // The text stays valid for the placeholders before each one replaced, since their runs keep their places:
        var markers = PlaceholderMarkers.Find(plainText);
        for (var index = markers.Count - 1; index >= 0; index--)
        {
            var marker = markers[index];
            if (marker.Placeholder is not { } placeholder || !PresentationPlaceholders.IsSupported(placeholder))
                continue;

            var value = ShownValueOf(placeholder, IsAlone(plainText, marker), values, unfilled);
            DrawingRunText.Replace(text, marker.Start, marker.Length, run => RunsOf(run, value));
        }
    }

    /// <summary>
    /// Returns the text a placeholder shows: a list within a sentence separated by commas, alone one entry per line,
    /// and every other value as it is; empty for a placeholder without a value.
    /// </summary>
    private static string ShownValueOf(TemplatePlaceholder placeholder, bool isAlone, IReadOnlyDictionary<string, string> values, ICollection<string> unfilled)
    {
        if (!values.TryGetValue(placeholder.Name, out var value) || value.Length is 0)
        {
            if (!unfilled.Contains(placeholder.Name))
                unfilled.Add(placeholder.Name);

            return string.Empty;
        }

        return placeholder.Kind is TemplatePlaceholderKind.LIST && !isAlone ? string.Join(", ", value.Split('\n')) : value;
    }

    private static bool IsAlone(string text, PlaceholderMarker marker) => text.Trim() == text.Substring(marker.Start, marker.Length);

    /// <summary>
    /// Returns the runs which show a value, in the look of the given run, with a line break between two lines.
    /// </summary>
    private static List<OpenXmlElement> RunsOf(A.Run run, string value)
    {
        var runs = new List<OpenXmlElement>();
        if (value.Length is 0)
            return runs;

        var lines = value.Split('\n');
        for (var index = 0; index < lines.Length; index++)
        {
            if (index > 0)
                runs.Add(new A.Break { RunProperties = (A.RunProperties?)run.RunProperties?.CloneNode(true) });

            var copy = (A.Run)run.CloneNode(true);
            copy.Text = new A.Text(lines[index]);
            runs.Add(copy);
        }

        return runs;
    }
}