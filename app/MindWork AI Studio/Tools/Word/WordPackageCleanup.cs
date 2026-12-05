using DocumentFormat.OpenXml;
using DocumentFormat.OpenXml.Packaging;

using W = DocumentFormat.OpenXml.Wordprocessing;

namespace AIStudio.Tools.Word;

/// <summary>
/// Removes from a Word document what only the removed body of its template used.
/// </summary>
internal static class WordPackageCleanup
{
    private const string RELATIONSHIPS_NAMESPACE = "http://schemas.openxmlformats.org/officeDocument/2006/relationships";

    /// <summary>
    /// Removes what only the removed body used, so that Word offers no repair and the document
    /// carries nothing of the template which nobody can see.
    /// </summary>
    /// <remarks>
    /// A picture, a chart, an embedded object, or the header of a removed section is a part of its
    /// own, which the body refers to by the ID of a relationship; the same holds for the target of a
    /// link. Whatever the remaining document no longer refers to goes. Comments of a template address
    /// whoever fills it, so they go, together with their marks in the text which stays. A footnote or
    /// endnote goes when no text calls it any longer, e.g., one of the sample text; one called from text
    /// which stays, e.g., in a filled template, stays. The separators always remain, which Word draws above
    /// the notes. This runs last, once the content is in place, so that whatever the document still refers
    /// to stays, e.g., the header of a first page of its own.
    /// </remarks>
    /// <param name="mainPart">The main part of the document, whose body was cleared or filled.</param>
    public static void RemoveWhatOnlyTheBodyUsed(MainDocumentPart mainPart)
    {
        // Marks of comments without their part would make Word offer a repair:
        foreach (var mark in mainPart.Document!.Descendants().Where(element => element is W.CommentRangeStart or W.CommentRangeEnd or W.CommentReference).ToList())
        {
            if (mark is W.CommentReference && mark.Parent is W.Run run && run.ChildElements.All(child => child is W.RunProperties or W.CommentReference))
                run.Remove();
            else
                mark.Remove();
        }

        var referencedIds = mainPart.Document!.Descendants()
            .SelectMany(element => element.GetAttributes())
            .Where(attribute => attribute.NamespaceUri == RELATIONSHIPS_NAMESPACE)
            .Select(attribute => attribute.Value)
            .OfType<string>()
            .ToHashSet(StringComparer.Ordinal);

        foreach (var part in mainPart.Parts.Where(pair => IsComment(pair.OpenXmlPart) || (IsContent(pair.OpenXmlPart) && !referencedIds.Contains(pair.RelationshipId))).ToList())
            mainPart.DeletePart(part.RelationshipId);

        foreach (var relationship in mainPart.HyperlinkRelationships.Concat<ReferenceRelationship>(mainPart.ExternalRelationships).Where(candidate => !referencedIds.Contains(candidate.Id)).ToList())
            mainPart.DeleteReferenceRelationship(relationship);

        var calledFootnotes = mainPart.Document.Descendants<W.FootnoteReference>().Select(reference => reference.Id?.Value).OfType<long>().ToHashSet();
        foreach (var footnote in mainPart.FootnotesPart?.Footnotes?.Elements<W.Footnote>().Where(note => IsNote(note.Type) && !calledFootnotes.Contains(note.Id?.Value ?? -1)).ToList() ?? [])
            footnote.Remove();

        var calledEndnotes = mainPart.Document.Descendants<W.EndnoteReference>().Select(reference => reference.Id?.Value).OfType<long>().ToHashSet();
        foreach (var endnote in mainPart.EndnotesPart?.Endnotes?.Elements<W.Endnote>().Where(note => IsNote(note.Type) && !calledEndnotes.Contains(note.Id?.Value ?? -1)).ToList() ?? [])
            endnote.Remove();
    }

    /// <summary>
    /// Whether the body refers to a part of this kind by the ID of its relationship.
    /// </summary>
    private static bool IsContent(OpenXmlPart part) => part is ImagePart
        or ChartPart
        or ExtendedChartPart
        or DiagramDataPart
        or DiagramLayoutDefinitionPart
        or DiagramStylePart
        or DiagramColorsPart
        or DiagramPersistLayoutPart
        or EmbeddedObjectPart
        or EmbeddedPackagePart
        or EmbeddedControlPersistencePart
        or AlternativeFormatImportPart
        or HeaderPart
        or FooterPart;

    /// <summary>
    /// Whether the part holds comments or their authors.
    /// </summary>
    private static bool IsComment(OpenXmlPart part) => part is WordprocessingCommentsPart
        or WordprocessingCommentsExPart
        or WordprocessingCommentsIdsPart
        or WordCommentsExtensiblePart
        or WordprocessingPeoplePart;

    /// <summary>
    /// Whether a footnote or endnote is a note of the text rather than a separator Word draws above the notes.
    /// </summary>
    private static bool IsNote(EnumValue<W.FootnoteEndnoteValues>? type) => (type?.InnerText ?? "normal") == "normal";
}