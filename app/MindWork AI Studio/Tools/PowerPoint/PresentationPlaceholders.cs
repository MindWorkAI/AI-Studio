using AIStudio.Tools.TemplatePlaceholders;

using A = DocumentFormat.OpenXml.Drawing;
using P = DocumentFormat.OpenXml.Presentation;

namespace AIStudio.Tools.PowerPoint;

/// <summary>
/// Collects the placeholders of AI Studio which a PowerPoint template holds, e.g., <c>{{project.name}}</c>, and what is
/// wrong with them, while PresentationTemplate.Read reads the template.
/// </summary>
/// <remarks>
/// <para>
/// A placeholder counts where the slides show it: in a shape of a slide master or a slide layout which is no placeholder
/// of PowerPoint, e.g., a text box with the name of a project, and in any text of a slide of the template. Such a
/// placeholder takes one value for the whole presentation. It counts where the runs of a paragraph hold it as plain text,
/// also across several runs; one which only the shown text holds, e.g., across a line break, is NOT_PLAIN_TEXT.
/// </para>
/// <para>
/// The prompt text of a placeholder of PowerPoint, e.g., "Click to add text", never shows on a slide. When the prompt
/// text of a slot of a layout is exactly one placeholder of AI Studio, e.g., <c>{{minutes.decisions}}</c>, the slot is
/// meant for what that placeholder holds; any other placeholder there is reported.
/// </para>
/// <para>
/// A slide takes neither the fields of a row which repeats for each entry nor a table of contents, so these are
/// NOT_SUPPORTED. A name which the catalog does not know stays where it is, as an UNKNOWN_NAME, and so does a text
/// which only looks like a placeholder, e.g., <c>{{meeting_date}}</c>, as LOOKS_LIKE_A_PLACEHOLDER.
/// </para>
/// </remarks>
internal sealed class PresentationPlaceholders
{
    private readonly List<PresentationPlaceholder> placeholders = [];
    private readonly List<PlaceholderIssue> issues = [];

    /// <summary>
    /// The placeholders the slides show, in the order of the template: slide masters with their layouts first, then
    /// the slides; a placeholder which shows twice is listed twice.
    /// </summary>
    public IReadOnlyList<PresentationPlaceholder> Placeholders => this.placeholders;

    /// <summary>
    /// The placeholders AI Studio cannot fill, and why.
    /// </summary>
    public IReadOnlyList<PlaceholderIssue> Issues => this.issues;

    /// <summary>
    /// Reads the shapes of a slide master or a slide layout which are no placeholders of PowerPoint, e.g., a text box.
    /// </summary>
    /// <param name="commonSlideData">The shapes of the slide master or the slide layout.</param>
    /// <param name="place">Whether they belong to a slide master or to a slide layout.</param>
    /// <param name="partUri">The part of the slide master or the slide layout.</param>
    public void VisitShapes(P.CommonSlideData? commonSlideData, PlaceholderPlace place, Uri partUri)
    {
        var placeName = NameOf(commonSlideData);
        foreach (var paragraph in commonSlideData?.ShapeTree?.Descendants<A.Paragraph>() ?? [])
        {
            if (!IsInPlaceholder(paragraph))
                this.VisitParagraph(paragraph, place, partUri, null, placeName);
        }
    }

    /// <summary>
    /// Reads all text of a slide of the template, that of its placeholders included.
    /// </summary>
    /// <param name="slide">The slide.</param>
    /// <param name="partUri">The part of the slide.</param>
    /// <param name="number">The number of the slide, as PresentationTemplate.Slides counts it.</param>
    public void VisitSlide(P.Slide slide, Uri partUri, int number)
    {
        foreach (var paragraph in slide.CommonSlideData?.ShapeTree?.Descendants<A.Paragraph>() ?? [])
            this.VisitParagraph(paragraph, PlaceholderPlace.SLIDE, partUri, number, null);
    }

    /// <summary>
    /// Reads the prompt text of a placeholder of PowerPoint on a slide master or a slide layout, and tells what its slot
    /// is meant for.
    /// </summary>
    /// <param name="promptText">The prompt text, as PromptTextOf reads it.</param>
    /// <param name="takesMeaning">Whether the placeholder is a slot which may be meant for a placeholder of AI Studio, e.g., one for text.</param>
    /// <param name="place">Whether the placeholder belongs to a slide master or to a slide layout.</param>
    /// <param name="placeName">The name of the slide master or the slide layout; empty for none.</param>
    /// <returns>The placeholder of AI Studio the slot is meant for; null when the prompt text names none, or not alone.</returns>
    public TemplatePlaceholder? ReadPromptText(string promptText, bool takesMeaning, PlaceholderPlace place, string placeName)
    {
        if (!promptText.Contains("{{", StringComparison.Ordinal))
            return null;

        this.AddLookalikes(promptText, place, null, placeName.Length > 0 ? placeName : null);
        var markers = PlaceholderMarkers.Find(promptText);
        if (takesMeaning && markers is [{ Placeholder: { } meaning } marker] && IsSupported(meaning) && promptText.Trim() == promptText.Substring(marker.Start, marker.Length))
            return meaning;

        foreach (var found in markers)
        {
            var kind = found.Placeholder is not { } placeholder
                ? PlaceholderIssueKind.UNKNOWN_NAME
                : takesMeaning && IsSupported(placeholder) ? PlaceholderIssueKind.NOT_ALONE : PlaceholderIssueKind.NOT_SUPPORTED;

            this.issues.Add(new PlaceholderIssue(kind, found.Placeholder?.Name ?? found.Name, place, null, placeName.Length > 0 ? placeName : null));
        }

        return null;
    }

    /// <summary>
    /// The prompt text of a placeholder of PowerPoint: the plain text of the runs of its paragraphs, one line each, with
    /// a RunText.BOUNDARY for anything else, e.g., a field.
    /// </summary>
    /// <param name="textBody">The text of the placeholder; null for none.</param>
    public static string PromptTextOf(P.TextBody? textBody) => textBody is null
        ? string.Empty
        : string.Join('\n', textBody.Elements<A.Paragraph>().Select(paragraph => DrawingRunText.Of(paragraph).Text));

    private void VisitParagraph(A.Paragraph paragraph, PlaceholderPlace place, Uri partUri, int? number, string? placeName)
    {
        var shownText = string.Concat(paragraph.Descendants<A.Text>().Select(text => text.Text));
        if (!shownText.Contains("{{", StringComparison.Ordinal))
            return;

        this.AddLookalikes(shownText, place, number, placeName);
        var shown = PlaceholderMarkers.Find(shownText);
        if (shown.Count is 0)
            return;

        var markers = PlaceholderMarkers.Find(DrawingRunText.Of(paragraph).Text);
        foreach (var marker in markers)
        {
            if (marker.Placeholder is not { } placeholder)
                this.issues.Add(new PlaceholderIssue(PlaceholderIssueKind.UNKNOWN_NAME, marker.Name, place, number, placeName));
            else if (!IsSupported(placeholder))
                this.issues.Add(new PlaceholderIssue(PlaceholderIssueKind.NOT_SUPPORTED, placeholder.Name, place, number, placeName));
            else
                this.placeholders.Add(new PresentationPlaceholder(placeholder, place, partUri));
        }

        // Placeholders which only the shown text holds, e.g., across a line break or within a field:
        var found = markers.Select(marker => marker.Name).ToList();
        foreach (var marker in shown)
        {
            if (!found.Remove(marker.Name))
                this.issues.Add(new PlaceholderIssue(PlaceholderIssueKind.NOT_PLAIN_TEXT, marker.Placeholder?.Name ?? marker.Name, place, number, placeName));
        }
    }

    /// <summary>
    /// Reports the texts which look like placeholders of AI Studio but are none, e.g., <c>{{meeting_date}}</c>, which
    /// stay on the slides as they are.
    /// </summary>
    private void AddLookalikes(string text, PlaceholderPlace place, int? number, string? placeName)
    {
        foreach (var lookalike in PlaceholderMarkers.FindLookalikes(text))
            this.issues.Add(new PlaceholderIssue(PlaceholderIssueKind.LOOKS_LIKE_A_PLACEHOLDER, lookalike, place, number, placeName));
    }

    /// <summary>
    /// Whether a slide can take the placeholder: neither a field of a row which repeats for each entry nor anything AI
    /// Studio makes itself, such as a table of contents.
    /// </summary>
    public static bool IsSupported(TemplatePlaceholder placeholder) => placeholder.Kind is not TemplatePlaceholderKind.GENERATED && PlaceholderCatalog.CollectionOf(placeholder.Name) is null;

    /// <summary>
    /// Whether a paragraph belongs to a placeholder of PowerPoint, whose text a slide master or a slide layout shows only
    /// as a prompt.
    /// </summary>
    public static bool IsInPlaceholder(A.Paragraph paragraph) => paragraph.Ancestors().Any(ancestor => TemplateSlideShapes.PlaceholderOf(ancestor) is not null);

    private static string? NameOf(P.CommonSlideData? commonSlideData) => commonSlideData?.Name?.Value is { Length: > 0 } name ? name : null;
}