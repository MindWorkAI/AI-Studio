using DocumentFormat.OpenXml;

using W = DocumentFormat.OpenXml.Wordprocessing;

namespace AIStudio.Tools.DocumentSegments.Word;

/// <summary>
/// A paragraph of a Word document as a segment, with all the writer needs to put it together again.
/// </summary>
/// <param name="Paragraph">The paragraph.</param>
/// <param name="Segment">Its words with tags.</param>
/// <param name="Pairs">What each pair of tags stands for.</param>
/// <param name="Placeholders">What each tag of its own stands for.</param>
/// <param name="TextFormats">The properties of the runs with words within each pair, and with 0 outside of any pair: the most common formatting there, or the formatting of a pair of formatting.</param>
/// <param name="PiecesBefore">What goes before the words: the starts of bookmarks, comments, and the like, and the parts of fields which go on in another paragraph, see WordSegmentReader.</param>
/// <param name="PiecesAfter">What goes after the words: the ends of bookmarks, comments, and the like, and the parts of fields which go on in another paragraph.</param>
/// <param name="HasMixedFormatting">Whether runs with words within the same pair differ in their formatting, which the new words do not keep; only when the formatting changes too often for pairs of formatting.</param>
/// <param name="AnnotationIds">The numbers for new changes of the change tracking, which all paragraphs of the document share.</param>
internal sealed record WordParagraph(
    W.Paragraph Paragraph,
    DocumentSegment Segment,
    IReadOnlyDictionary<int, WordPair> Pairs,
    IReadOnlyDictionary<int, WordAtom> Placeholders,
    IReadOnlyDictionary<int, W.RunProperties?> TextFormats,
    IReadOnlyList<WordPiece> PiecesBefore,
    IReadOnlyList<WordPiece> PiecesAfter,
    bool HasMixedFormatting,
    WordAnnotationIds AnnotationIds)
{
    /// <summary>
    /// All elements the tags stand for, in the order they stood in the paragraph.
    /// </summary>
    public IEnumerable<WordAtom> AtomsInOrder => this.Placeholders.Values
        .Concat(this.Pairs.Values.OfType<WordBoundaryPair>().SelectMany(pair => new[] { pair.Opening, pair.Closing }))
        .OrderBy(atom => atom.Order);

    /// <summary>
    /// The elements the writer moves into the new paragraph, or copies, which are out of the document while it writes.
    /// </summary>
    public IEnumerable<OpenXmlElement> MovedElements => this.PiecesBefore
        .Concat(this.PiecesAfter)
        .Concat(this.AtomsInOrder.SelectMany(atom => atom.Pieces))
        .Select(piece => piece.Element)
        .Concat(this.Pairs.Values.OfType<WordContainerPair>().Select(pair => pair.Container));

    /// <summary>
    /// Hands out a number for a new change of the change tracking, see WordAnnotationIds.
    /// </summary>
    public string NextAnnotationId() => this.AnnotationIds.Next(this.MovedElements);

    /// <summary>
    /// The properties for new words within a pair, or outside of any pair for 0.
    /// </summary>
    /// <remarks>
    /// Words within a pair without words of its own, e.g., when the model moved them there, get the
    /// properties of the words outside of any pair, or else of the first words of the paragraph.
    /// </remarks>
    /// <param name="pairId">The number of the innermost pair; 0 for none.</param>
    public W.RunProperties? TextFormatOf(int pairId)
    {
        if (this.TextFormats.TryGetValue(pairId, out var format) || this.TextFormats.TryGetValue(0, out format))
            return format;

        return this.TextFormats.Values.FirstOrDefault();
    }
}