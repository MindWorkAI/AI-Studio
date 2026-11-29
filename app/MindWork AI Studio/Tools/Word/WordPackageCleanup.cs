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
    /// link. Whatever the remaining document no longer refers to goes. Comments are attached to the
    /// removed text, and footnotes and endnotes are called from it, so they go as well. Only the
    /// separators remain, which Word draws above the notes. This runs last, once the content is in
    /// place, so that whatever the document still refers to stays, e.g., the header of a first page of its own.
    /// </remarks>
    /// <param name="mainPart">The main part of the document, whose body was cleared.</param>
    public static void RemoveWhatOnlyTheBodyUsed(MainDocumentPart mainPart)
    {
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

        foreach (var footnote in mainPart.FootnotesPart?.Footnotes?.Elements<W.Footnote>().Where(note => IsNote(note.Type)).ToList() ?? [])
            footnote.Remove();

        foreach (var endnote in mainPart.EndnotesPart?.Endnotes?.Elements<W.Endnote>().Where(note => IsNote(note.Type)).ToList() ?? [])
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