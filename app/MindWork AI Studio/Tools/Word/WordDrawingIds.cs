using DocumentFormat.OpenXml;
using DocumentFormat.OpenXml.Packaging;

using DW = DocumentFormat.OpenXml.Drawing.Wordprocessing;

namespace AIStudio.Tools.Word;

/// <summary>
/// Gives copies of drawings, such as pictures, shapes, and text boxes, IDs which no other drawing of the document has.
/// </summary>
/// <remarks>
/// Every drawing of a document needs an ID of its own in its properties (<c>wp:docPr</c>), across the body, the headers
/// and footers, the notes, and the comments: a copy which repeats an ID makes the file invalid, and Word reports it as
/// damaged. A new ID is the smallest one which no drawing has, so the IDs stay small and never wrap around. The IDs
/// which Word 2010 and later give drawings for their own use go from a copy, as those of paragraphs do; Word gives
/// new ones when it saves.
/// </remarks>
/// <param name="used">The IDs which the drawings of the document have.</param>
internal sealed class WordDrawingIds(HashSet<uint> used)
{
    /// <summary>
    /// The namespace of the IDs which Word 2010 and later give drawings, which a copy must not repeat.
    /// </summary>
    private const string WORD_2010_DRAWING_NAMESPACE = "http://schemas.microsoft.com/office/word/2010/wordprocessingDrawing";

    private uint candidate = 1;

    /// <summary>
    /// Collects the IDs of the drawings of a document.
    /// </summary>
    public static WordDrawingIds Of(MainDocumentPart mainPart)
    {
        List<OpenXmlPartRootElement?> roots = [mainPart.Document, mainPart.FootnotesPart?.Footnotes, mainPart.EndnotesPart?.Endnotes, mainPart.WordprocessingCommentsPart?.Comments];
        roots.AddRange(mainPart.HeaderParts.Select(part => part.Header));
        roots.AddRange(mainPart.FooterParts.Select(part => part.Footer));

        var used = roots.OfType<OpenXmlPartRootElement>()
            .SelectMany(root => root.Descendants<DW.DocProperties>())
            .Select(properties => properties.Id?.Value)
            .OfType<uint>()
            .ToHashSet();

        return new WordDrawingIds(used);
    }

    /// <summary>
    /// Gives each drawing within a copy an ID of its own.
    /// </summary>
    public void Renew(OpenXmlElement copy)
    {
        foreach (var properties in copy.Descendants<DW.DocProperties>())
        {
            while (!used.Add(this.candidate))
                this.candidate++;

            properties.Id = this.candidate;
        }

        foreach (var drawing in copy.Descendants().Where(element => element is DW.Anchor or DW.Inline))
        {
            drawing.RemoveAttribute("anchorId", WORD_2010_DRAWING_NAMESPACE);
            drawing.RemoveAttribute("editId", WORD_2010_DRAWING_NAMESPACE);
        }
    }
}