using DocumentFormat.OpenXml;

using DW = DocumentFormat.OpenXml.Drawing.Wordprocessing;
using W = DocumentFormat.OpenXml.Wordprocessing;

namespace AIStudio.Tools.Word;

/// <summary>
/// Replaces a region of a Word template, i.e., consecutive blocks of one container, with new blocks.
/// </summary>
/// <remarks>
/// What lies around the region stays exactly as it was. The region keeps what the rest of the document depends on:
/// the marks of bookmarks and permissions wrap the new blocks, so that a REF field still finds its bookmark; the
/// section in which the region starts runs on to the last new paragraph; shapes placed in relation to the page or
/// its margins move to the first new paragraph, as they belong to the design rather than to the text; and where the
/// region starts or ends a page, so do the new blocks, so that what follows the region stays on a page of its own.
/// A shape placed in relation to a paragraph of the region goes with it, and one which the new blocks hold themselves,
/// e.g., in a row of a table which stays, keeps its place there. When the new blocks end with a table, an empty
/// paragraph after it carries what only a paragraph can: the shapes, the end of a page, and the end of a section.
/// </remarks>
internal static class WordRegions
{
    /// <summary>
    /// Whether blocks make up a region which can be replaced: consecutive children of one container, with nothing
    /// but marks of ranges between them.
    /// </summary>
    /// <param name="blocks">The blocks, in their order.</param>
    /// <returns>Whether they can be replaced.</returns>
    public static bool CanReplace(IReadOnlyList<OpenXmlElement> blocks)
    {
        if (blocks.Count is 0 || blocks[0].Parent is not { } parent)
            return false;

        for (var index = 1; index < blocks.Count; index++)
            if (blocks[index].Parent != parent || !blocks[index - 1].ElementsAfter().TakeWhile(element => element != blocks[index]).All(WordParagraphText.MarksRange) || !blocks[index - 1].ElementsAfter().Contains(blocks[index]))
                return false;

        return true;
    }

    /// <summary>
    /// Returns what a region holds: its blocks and the marks of ranges between them.
    /// </summary>
    /// <param name="blocks">The blocks of the region, see CanReplace.</param>
    /// <returns>The elements, in their order.</returns>
    public static List<OpenXmlElement> ElementsOf(IReadOnlyList<OpenXmlElement> blocks)
    {
        var first = blocks[0];
        var last = blocks[^1];
        return first == last ? [first] : first.ElementsAfter().TakeWhile(element => element != last).Prepend(first).Append(last).ToList();
    }

    /// <summary>
    /// Replaces the blocks of a region with new ones.
    /// </summary>
    /// <param name="blocks">The blocks of the region, see CanReplace.</param>
    /// <param name="content">The new blocks; at least one.</param>
    public static void Replace(IReadOnlyList<OpenXmlElement> blocks, IReadOnlyList<OpenXmlElement> content)
    {
        var first = blocks[0];
        var region = ElementsOf(blocks);

        // A shape which the new blocks hold as well, e.g., in a copy of a row of a table which stays, keeps its place there:
        var keptShapes = content.SelectMany(block => block.Descendants<DW.DocProperties>()).Select(properties => properties.Id?.Value).OfType<uint>().ToHashSet();
        var marks = region.SelectMany(element => element.Descendants().Prepend(element)).Where(element => element is W.BookmarkStart or W.BookmarkEnd or W.PermStart or W.PermEnd).ToList();
        var sections = region.OfType<W.Paragraph>().Select(paragraph => paragraph.ParagraphProperties?.SectionProperties).OfType<W.SectionProperties>().ToList();
        var shapes = region.SelectMany(element => element.Descendants<W.Run>()).Where(run => IsPlacedOnThePage(run) && !run.Descendants<DW.DocProperties>().Any(properties => properties.Id?.Value is { } id && keptShapes.Contains(id))).ToList();
        var pageBreaks = PageBreaksOf(region);

        // A table carries no shapes, nor the end of a page or of a section, but a paragraph after it does:
        var newBlocks = content.ToList();
        if (newBlocks[^1] is not W.Paragraph && (shapes.Count > 0 || pageBreaks.After || sections.Count > 0))
            newBlocks.Add(new W.Paragraph());

        // Where the region starts or ends a page, so does its content, e.g., at the end of a page kept free:
        if (pageBreaks.Before && newBlocks[0] is W.Paragraph firstNewParagraph)
            (firstNewParagraph.ParagraphProperties ?? firstNewParagraph.PrependChild(new W.ParagraphProperties())).PageBreakBefore = new W.PageBreakBefore();
        else if (pageBreaks.Before)
            newBlocks.Insert(0, new W.Paragraph(new W.Run(new W.Break { Type = W.BreakValues.Page })));

        if (pageBreaks.After && newBlocks[^1] is W.Paragraph lastNewParagraph)
            lastNewParagraph.Append(new W.Run(new W.Break { Type = W.BreakValues.Page }));

        // Two tables in a row become one in Word:
        if (newBlocks[0] is W.Table && PreviousBlockOf(first) is W.Table)
            newBlocks.Insert(0, new W.Paragraph());

        foreach (var block in newBlocks)
            first.InsertBeforeSelf(block);

        foreach (var mark in marks)
            mark.Remove();

        foreach (var shape in shapes)
            shape.Remove();

        foreach (var section in sections)
            section.Remove();

        // A mark between the blocks has left the region already:
        foreach (var element in region.Where(element => element.Parent is not null))
            element.Remove();

        // Marks which start a range go before the new blocks, those which end one after them:
        var firstBlock = newBlocks[0];
        var lastBlock = newBlocks[^1];
        foreach (var start in marks.Where(mark => mark is W.BookmarkStart or W.PermStart))
            firstBlock.InsertBeforeSelf(start);

        foreach (var end in marks.Where(mark => mark is W.BookmarkEnd or W.PermEnd).Reverse())
            lastBlock.InsertAfterSelf(end);

        if (newBlocks.OfType<W.Paragraph>().FirstOrDefault() is { } firstParagraph)
        {
            OpenXmlElement? previous = firstParagraph.ParagraphProperties;
            foreach (var shape in shapes)
                previous = previous is null ? firstParagraph.PrependChild(shape) : previous.InsertAfterSelf(shape);
        }

        if (sections.Count > 0 && lastBlock is W.Paragraph lastParagraph)
            KeepSectionsAround(lastParagraph, sections);
    }

    /// <summary>
    /// Keeps the layout of what lies around a region whose blocks ended sections: the section in which the region
    /// starts runs on over the new blocks, and the section after the region states the headers and footers which it
    /// inherited from the sections within the region.
    /// </summary>
    /// <remarks>
    /// Word lets a section without a header or footer of a kind show the one of the section before it. Once the
    /// sections within the region go, the section after it would inherit from the one in which the region starts
    /// instead. When the region runs to the end of the body, the section in which it starts becomes the last one:
    /// the last section would otherwise hold nothing, and Word would show an empty page for it.
    /// </remarks>
    /// <param name="lastParagraph">The last new paragraph.</param>
    /// <param name="sections">The sections which the blocks of the region ended, in their order.</param>
    private static void KeepSectionsAround(W.Paragraph lastParagraph, IReadOnlyList<W.SectionProperties> sections)
    {
        var kept = sections[0];
        var block = lastParagraph.Parent is W.Body ? lastParagraph : lastParagraph.Ancestors().FirstOrDefault(ancestor => ancestor.Parent is W.Body) ?? lastParagraph;
        var following = block.ElementsAfter().SelectMany(element => element.Descendants().Prepend(element)).OfType<W.SectionProperties>().FirstOrDefault();
        if (following is { Parent: W.Body } && block.ElementsAfter().TakeWhile(element => element != following).All(WordParagraphText.MarksRange))
        {
            following.InsertBeforeSelf(kept);
            following.Remove();
            return;
        }

        if (following is not null)
            foreach (var removed in sections.Skip(1).Reverse())
                foreach (var reference in removed.Elements<W.HeaderFooterReferenceType>())
                    if (!following.Elements<W.HeaderFooterReferenceType>().Any(candidate => IsOfTheSameKind(candidate, reference)))
                        following.PrependChild(reference.CloneNode(true));

        var properties = lastParagraph.ParagraphProperties ?? lastParagraph.PrependChild(new W.ParagraphProperties());
        properties.RemoveAllChildren<W.SectionProperties>();
        if (properties.GetFirstChild<W.ParagraphPropertiesChange>() is { } change)
            change.InsertBeforeSelf(kept);
        else
            properties.Append(kept);
    }

    /// <summary>
    /// Finds out whether a region breaks a page before its first text, or after its last one.
    /// </summary>
    /// <remarks>
    /// A page break which follows the last text, e.g., in a paragraph which holds nothing else, ends the page of the
    /// region, so that what follows the region starts on a new page. One before the first text starts the region on a
    /// new page, also as the switch of a paragraph to start on one. A region without any text, e.g., empty paragraphs
    /// which keep a page free, ends its page at most: what comes before it decides where it starts. Breaks between the
    /// texts go with the sample text, and so does text in shapes, which floats apart from the flow of the text.
    /// </remarks>
    /// <param name="region">What the region holds, see ElementsOf.</param>
    /// <returns>Where the region breaks pages at its edges.</returns>
    private static PageBreaksAtTheEdges PageBreaksOf(IEnumerable<OpenXmlElement> region)
    {
        var hasText = false;
        var isBefore = false;
        var isAfter = false;
        foreach (var element in region.SelectMany(FlowOf))
        {
            if (element is W.Break pageBreak && pageBreak.Type?.Value == W.BreakValues.Page || element is W.Paragraph paragraph && paragraph.ParagraphProperties?.PageBreakBefore.IsOn is true)
            {
                isBefore |= !hasText;
                isAfter = true;
            }
            else if (element is W.Text text && !string.IsNullOrWhiteSpace(text.Text) && !(text.Parent is W.Run run && WordOutlineText.IsHidden(run)))
            {
                hasText = true;
                isAfter = false;
            }
        }

        return new PageBreaksAtTheEdges(hasText && isBefore, isAfter);
    }

    /// <summary>
    /// Returns an element and what it holds in the flow of the text, in their order: without shapes, pictures,
    /// embedded objects, and deleted text.
    /// </summary>
    private static IEnumerable<OpenXmlElement> FlowOf(OpenXmlElement element)
    {
        if (element is AlternateContent or W.Drawing or W.Picture or W.EmbeddedObject or W.DeletedRun or W.MoveFromRun)
            yield break;

        yield return element;
        foreach (var descendant in element.ChildElements.SelectMany(FlowOf))
            yield return descendant;
    }

    /// <summary>
    /// Whether a region breaks a page before its first text, and after its last one.
    /// </summary>
    private sealed record PageBreaksAtTheEdges(bool Before, bool After);

    /// <summary>
    /// Whether two references name a header, or a footer, for the same pages.
    /// </summary>
    private static bool IsOfTheSameKind(W.HeaderFooterReferenceType first, W.HeaderFooterReferenceType second) => first is W.HeaderReference == second is W.HeaderReference && first.PageType == second.PageType;

    /// <summary>
    /// Whether a run holds a shape placed in relation to the page or its margins.
    /// </summary>
    private static bool IsPlacedOnThePage(W.Run run) => run.Descendants<DW.Anchor>().FirstOrDefault() is { } anchor
        && anchor.HorizontalPosition?.RelativeFrom?.Value is { } horizontal && anchor.VerticalPosition?.RelativeFrom?.Value is { } vertical
        && (horizontal == DW.HorizontalRelativePositionValues.Page || horizontal == DW.HorizontalRelativePositionValues.Margin || horizontal == DW.HorizontalRelativePositionValues.LeftMargin || horizontal == DW.HorizontalRelativePositionValues.RightMargin || horizontal == DW.HorizontalRelativePositionValues.InsideMargin || horizontal == DW.HorizontalRelativePositionValues.OutsideMargin)
        && (vertical == DW.VerticalRelativePositionValues.Page || vertical == DW.VerticalRelativePositionValues.Margin || vertical == DW.VerticalRelativePositionValues.TopMargin || vertical == DW.VerticalRelativePositionValues.BottomMargin || vertical == DW.VerticalRelativePositionValues.InsideMargin || vertical == DW.VerticalRelativePositionValues.OutsideMargin);

    private static OpenXmlElement? PreviousBlockOf(OpenXmlElement element) => element.ElementsBefore().Reverse().FirstOrDefault(candidate => !WordParagraphText.MarksRange(candidate));
}