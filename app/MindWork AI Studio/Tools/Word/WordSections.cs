using DocumentFormat.OpenXml;

using W = DocumentFormat.OpenXml.Wordprocessing;

namespace AIStudio.Tools.Word;

/// <summary>
/// Decides which sections of a Word template a document keeps, and what they take over from the sections which go with the body.
/// </summary>
/// <remarks>
/// A section of Word holds the layout of its pages, e.g., their size, margins, and columns, and refers to their
/// headers and footers. The pages of the answer take the layout of the main section of the template, see
/// WordTemplatePages, and the headers and footers the last section inherits, see MergeSections. A first page with
/// columns of its own keeps a section of its own, see FirstPageSectionOf and EndFirstPage.
/// </remarks>
internal static class WordSections
{
    /// <summary>
    /// Returns the properties of the first section, when the first page keeps a layout of its own.
    /// </summary>
    /// <remarks>
    /// Some templates run the text of their first page in other columns than the one of the pages
    /// after it, e.g., next to a wide margin for pictures, which is on the left on the first page and
    /// on the right on the others. Then the first page stays a section of its own. A cover page stays
    /// with its own sections anyway, and so does the document take the layout of the main section
    /// throughout when the text of the first page only starts further down.
    /// </remarks>
    /// <param name="body">The body of the template, not cleared yet.</param>
    /// <param name="pages">What the pages of the template hold.</param>
    /// <returns>A copy of the properties; null when the first page takes the layout of the main section.</returns>
    public static W.SectionProperties? FirstPageSectionOf(W.Body body, WordTemplatePages pages)
    {
        var sections = body.Descendants<W.SectionProperties>().ToList();
        if (pages.FirstPageIsCover || sections.Count < 2 || pages.MainSection is not { } mainSection || mainSection == sections[0])
            return null;

        return WordTextArea.Of(sections[0]).HasSameColumnsAs(WordTextArea.Of(mainSection)) ? null : (W.SectionProperties)sections[0].CloneNode(true);
    }

    /// <summary>
    /// Ends the first page after the blocks which fit on it, with the properties of its own section.
    /// </summary>
    /// <remarks>
    /// Where Word breaks the page is up to the fonts at hand, so the section ends where an estimate
    /// finds the page well filled, see WordLayoutEstimate. When everything fits, the document has a
    /// single section, the one of the first page.
    /// </remarks>
    /// <param name="content">The paragraphs and tables of the document.</param>
    /// <param name="firstPageSection">The properties of the section of the first page.</param>
    /// <param name="lastSection">The properties of the last section, which the body ends with.</param>
    /// <param name="estimate">Estimates how much room the content takes up.</param>
    /// <returns>The properties of the section which the body ends with, and the index of the first
    /// block of the next page in the content; its count when everything fits on the first page.</returns>
    public static WordFirstPageEnd EndFirstPage(List<OpenXmlElement> content, W.SectionProperties firstPageSection, W.SectionProperties lastSection, WordLayoutEstimate estimate)
    {
        var count = estimate.CountFittingOnFirstPage(content, WordTextArea.Of(firstPageSection));
        if (count == content.Count)
        {
            lastSection.Parent!.ReplaceChild(firstPageSection, lastSection);
            return new(firstPageSection, count);
        }

        // The last paragraph of a section carries its properties:
        if (content[count - 1] is W.Paragraph lastParagraph)
            (lastParagraph.ParagraphProperties ??= new W.ParagraphProperties()).SectionProperties = firstPageSection;
        else
            content.Insert(count++, new W.Paragraph(new W.ParagraphProperties { SectionProperties = firstPageSection }));

        // An empty paragraph which separates two blocks would start the next page with a gap:
        if (count < content.Count && content[count] is W.Paragraph { HasChildren: false })
            content.RemoveAt(count);

        return new(lastSection, count);
    }

    /// <summary>
    /// Gives the last section the layout of the main section, and what the document keeps of the
    /// sections before it, which go with the body.
    /// </summary>
    /// <remarks>
    /// The pages of the answer take the layout of the main section, which holds the text of the
    /// template, see WordTemplatePages; sections after it go, e.g., pages of instructions with
    /// headers of their own. So the last section becomes a copy of the main one.
    ///
    /// Templates of organizations often start with a section of their own, e.g., a cover page. Its
    /// headers and footers carry the logos and the address, and the sections after it state none:
    /// Word lets a section without a header or footer of a kind inherit the one of the section
    /// before. So the last section takes the headers and footers for regular and even pages which it
    /// inherits. The first page of the document is the first page of the template, so its header and
    /// footer, and whether it has ones of its own at all, come from the first section, e.g., a big
    /// picture above the title. The template leaves room below such a header with a larger top margin
    /// on the first page, which the space this returns stands in for.
    ///
    /// Sections may stay before the last one: those of a cover page and of what follows it up to the
    /// text, or the section of a first page with columns of its own, see FirstPageSectionOf. They
    /// bring their headers and footers along, and the last section inherits them, as in Word. It takes
    /// only those which the sections between them state, and none the sections before refer to as
    /// well: Word refuses a document in which two sections refer to the same header or footer, which
    /// the validator of the Open XML SDK does not notice. After a first page of its own, or a front
    /// matter with a section of its own, the last section starts on a new page, whatever the section
    /// before it in the template did.
    /// </remarks>
    /// <param name="body">The body of the template, not cleared yet, after WordTemplatePages.Prepare.</param>
    /// <param name="pages">What the pages of the template hold.</param>
    /// <param name="keepsFirstPage">Whether the first page stays a section of its own.</param>
    /// <returns>How much further down the text of the first page starts than on the other pages, in twentieths of a point; 0 when it does not.</returns>
    public static int MergeSections(W.Body body, WordTemplatePages pages, bool keepsFirstPage)
    {
        var lastSection = body.Elements<W.SectionProperties>().LastOrDefault();
        var sections = body.Descendants<W.SectionProperties>().ToList();
        if (lastSection is null || sections.Count < 2)
            return 0;

        var mainIndex = pages.MainSection is { } mainSection ? sections.IndexOf(mainSection) : -1;
        if (mainIndex < 0)
            mainIndex = sections.Count - 1;

        if (mainIndex < sections.Count - 1)
        {
            var copy = (W.SectionProperties)sections[mainIndex].CloneNode(true);
            body.ReplaceChild(copy, lastSection);
            lastSection = copy;
        }

        var firstSection = sections[0];
        var sectionsBefore = keepsFirstPage ? 1 : pages.SectionsOfFrontMatter;
        var partsOfSectionsBefore = sections.Take(sectionsBefore).SelectMany(section => section.Elements<W.HeaderFooterReferenceType>()).Select(reference => reference.Id?.Value).ToHashSet();
        var references = new Dictionary<ReferenceKind, W.HeaderFooterReferenceType>();
        foreach (var reference in sections.Take(mainIndex + 1).Skip(sectionsBefore).SelectMany(section => section.Elements<W.HeaderFooterReferenceType>()))
            if (sectionsBefore > 0 ? !partsOfSectionsBefore.Contains(reference.Id?.Value) : reference.PageType is not "first")
                references[ReferenceKind.Of(reference)] = reference;

        if (sectionsBefore is 0)
            foreach (var reference in firstSection.Elements<W.HeaderFooterReferenceType>().Where(reference => reference.PageType is "first"))
                references[ReferenceKind.Of(reference)] = reference;

        //
        // The references go first in the properties of a section. Cloned before the old ones are
        // removed, since some of them are among those, and kept in the order of the template:
        //
        var mergedReferences = references.Values.Select(reference => (W.HeaderFooterReferenceType)reference.CloneNode(true)).ToList();
        foreach (var reference in lastSection.Elements<W.HeaderFooterReferenceType>().ToList())
            reference.Remove();

        for (var index = mergedReferences.Count - 1; index >= 0; index--)
            lastSection.PrependChild(mergedReferences[index]);

        if (keepsFirstPage || pages.FrontMatterEndsSection)
            lastSection.RemoveAllChildren<W.SectionType>();

        if (sectionsBefore > 0)
            return 0;

        lastSection.RemoveAllChildren<W.TitlePage>();
        if (firstSection.GetFirstChild<W.TitlePage>().IsOn)
            InsertTitlePage(lastSection);

        return Math.Max(0, WordTextArea.Of(firstSection).Top - WordTextArea.Of(lastSection).Top);
    }

    /// <summary>
    /// Lets a section run in a single column, e.g., once the text of its columns became a table, see WordAlignedColumns.
    /// </summary>
    /// <param name="section">The properties of the section.</param>
    public static void SwitchToOneColumn(W.SectionProperties section) => section.RemoveAllChildren<W.Columns>();

    /// <summary>
    /// Switches on a header and footer of their own for the first page of a section.
    /// </summary>
    /// <remarks>
    /// The schema wants the switch after the layout of the page and before the direction of its text.
    /// </remarks>
    private static void InsertTitlePage(W.SectionProperties section)
    {
        string[] followers = ["textDirection", "bidi", "rtlGutter", "docGrid", "printerSettings", "footnoteColumns", "sectPrChange"];
        section.InsertBeforeFirst(new W.TitlePage(), element => followers.Contains(element.LocalName));
    }

    /// <summary>
    /// What a reference of a section refers to: a header or a footer, for which pages of the section.
    /// </summary>
    /// <param name="IsHeader">Whether it refers to a header rather than a footer.</param>
    /// <param name="PageType">The pages which show it, see WordElementExtensions.PageType.</param>
    private readonly record struct ReferenceKind(bool IsHeader, string PageType)
    {
        public static ReferenceKind Of(W.HeaderFooterReferenceType reference) => new(reference is W.HeaderReference, reference.PageType);
    }
}