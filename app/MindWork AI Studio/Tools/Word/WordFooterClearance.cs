using DocumentFormat.OpenXml.Packaging;

using W = DocumentFormat.OpenXml.Wordprocessing;

namespace AIStudio.Tools.Word;

/// <summary>
/// Keeps the text of a document clear of the shapes which float in its footers.
/// </summary>
/// <remarks>
/// Word keeps the text away from the text of a footer, but not from the shapes floating in it, e.g., an address in
/// a text box. Templates keep their sample text short enough to end above them; an answer runs on.
/// </remarks>
internal static class WordFooterClearance
{
    /// <summary>
    /// The distance between the bottom edge of the page and the footer when the section states none, in twentieths of a point: half an inch, as in Word.
    /// </summary>
    private const uint DEFAULT_FOOTER_DISTANCE = 720;

    /// <summary>
    /// Moves the bottom margin of the sections up as far as the shapes of their footers reach across
    /// the text, see WordShapes.FootOf.
    /// </summary>
    /// <remarks>
    /// Templates keep their sample text short enough to end above such a shape, e.g., an address in
    /// a text box above the bottom margin; an answer runs on. The footers which count are those the
    /// pages of a section show: the one of its first page, when it has one of its own, and those of
    /// the others. A first page which stays a section of its own counts the footer of its first page
    /// only, and the last section after it inherits the footers it does not state, as in Word. So it
    /// does from the sections of a cover page and what follows it, whose margins stay as they are.
    /// </remarks>
    /// <param name="mainPart">The main part of the document, which keeps the footers.</param>
    /// <param name="firstPageSection">The properties of the section of the first page; null when the first page has none of its own.</param>
    /// <param name="lastSection">The properties of the last section; null when the body states none.</param>
    /// <param name="pages">What the pages of the template hold, e.g., the sections of a cover page.</param>
    /// <param name="estimate">Estimates the height of the paragraphs of the footers.</param>
    public static void KeepTextClearOfFooters(MainDocumentPart mainPart, W.SectionProperties? firstPageSection, W.SectionProperties? lastSection, WordTemplatePages pages, WordLayoutEstimate estimate)
    {
        var hasEvenPages = mainPart.DocumentSettingsPart?.Settings?.GetFirstChild<W.EvenAndOddHeaders>().IsOn is true;
        if (firstPageSection is not null)
            KeepTextClearOf(FootersOf(mainPart, firstPageSection, [], true, hasEvenPages), firstPageSection, estimate);

        var sectionsBefore = firstPageSection is not null
            ? new List<W.SectionProperties> { firstPageSection }
            : pages.FrontMatter.Select(block => (block as W.Paragraph)?.ParagraphProperties?.SectionProperties).OfType<W.SectionProperties>().ToList();

        if (lastSection is not null)
            KeepTextClearOf(FootersOf(mainPart, lastSection, sectionsBefore, false, hasEvenPages), lastSection, estimate);
    }

    /// <summary>
    /// Moves the bottom margin of some sections up as far as the shapes of their footers reach across the text,
    /// e.g., of the sections of a filled template whose regions took the content.
    /// </summary>
    /// <param name="mainPart">The main part of the document, which keeps the footers.</param>
    /// <param name="sections">The properties of all sections of the document, in their order.</param>
    /// <param name="withNewText">The properties of the sections whose text changed.</param>
    /// <param name="estimate">Estimates the height of the paragraphs of the footers.</param>
    public static void KeepTextClearOfFooters(MainDocumentPart mainPart, IReadOnlyList<W.SectionProperties> sections, IReadOnlySet<W.SectionProperties> withNewText, WordLayoutEstimate estimate)
    {
        var hasEvenPages = mainPart.DocumentSettingsPart?.Settings?.GetFirstChild<W.EvenAndOddHeaders>().IsOn is true;
        for (var index = 0; index < sections.Count; index++)
            if (withNewText.Contains(sections[index]))
                KeepTextClearOf(FootersOf(mainPart, sections[index], sections.Take(index).ToList(), false, hasEvenPages), sections[index], estimate);
    }

    /// <summary>
    /// Returns the footers which the pages of a section show.
    /// </summary>
    /// <param name="mainPart">The main part of the document, which keeps the footers.</param>
    /// <param name="section">The properties of the section.</param>
    /// <param name="sectionsBefore">The properties of the sections before it, in the order of the document, whose footers it inherits.</param>
    /// <param name="firstPageOnly">Whether only the first page of the section counts.</param>
    /// <param name="hasEvenPages">Whether the document shows other headers and footers on even pages.</param>
    private static IEnumerable<W.Footer> FootersOf(MainDocumentPart mainPart, W.SectionProperties section, IReadOnlyList<W.SectionProperties> sectionsBefore, bool firstPageOnly, bool hasEvenPages)
    {
        var hasFirstPage = section.GetFirstChild<W.TitlePage>().IsOn;
        var pages = new List<string>();
        if (hasFirstPage)
            pages.Add("first");

        if (!firstPageOnly || !hasFirstPage)
            pages.Add("default");

        if (!firstPageOnly && hasEvenPages)
            pages.Add("even");

        // The nearest section which states a footer of a kind passes it on:
        var references = sectionsBefore.Reverse().Prepend(section).SelectMany(candidate => candidate.Elements<W.FooterReference>()).ToList();
        foreach (var page in pages)
            if (references.FirstOrDefault(reference => reference.PageType == page)?.Id?.Value is { } id && mainPart.TryGetPartById(id, out var part) && part is FooterPart { Footer: { } footer })
                yield return footer;
    }

    /// <summary>
    /// Moves the bottom margin of a section up as far as the shapes of its footers reach across the text.
    /// </summary>
    private static void KeepTextClearOf(IEnumerable<W.Footer> footers, W.SectionProperties section, WordLayoutEstimate estimate)
    {
        if (section.GetFirstChild<W.PageMargin>() is not { } margin)
            return;

        var area = WordTextArea.Of(section);
        var foot = footers.Select(footer => WordShapes.FootOf(footer, area, (int)(margin.Footer?.Value ?? DEFAULT_FOOTER_DISTANCE), estimate)).DefaultIfEmpty(0).Max();

        // A negative margin keeps its size even when the footer grows:
        if (foot > area.Bottom)
            margin.Bottom = margin.Bottom?.Value < 0 ? -foot : foot;
    }
}