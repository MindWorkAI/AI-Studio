using System.Globalization;

using DocumentFormat.OpenXml;

namespace AIStudio.Tools.DocumentSegments.Word;

/// <summary>
/// Hands out numbers for the changes of the change tracking which the writer adds to a Word document, e.g., the
/// second part of an insertion, which no change, comment, or bookmark of the document uses yet.
/// </summary>
/// <remarks>
/// <para>
/// Word tells these apart by their numbers and offers to repair a document in which two of them share one.
/// </para>
/// <para>
/// The numbers of the document are searched once, at the first need, so that a long document is not searched again
/// for each paragraph; from then on, only the writer adds numbers, each one higher than the last. While the writer
/// puts a paragraph together, the elements it moves back are out of the document, so the writer names them.
/// </para>
/// </remarks>
/// <param name="roots">The parts of the document whose paragraphs are segments, e.g., the body and the headers.</param>
internal sealed class WordAnnotationIds(IReadOnlyList<OpenXmlElement> roots)
{
    private const string WORDPROCESSING_NAMESPACE = "http://schemas.openxmlformats.org/wordprocessingml/2006/main";

    private int? next;

    /// <summary>
    /// Hands out the next free number.
    /// </summary>
    /// <param name="detached">The elements which are out of the document right now and go back into it, e.g., those of the paragraph the writer puts together.</param>
    public string Next(IEnumerable<OpenXmlElement> detached)
    {
        var id = this.next ?? HighestId(roots.Concat(detached)) + 1;
        this.next = id + 1;
        return id.ToString(CultureInfo.InvariantCulture);
    }

    private static int HighestId(IEnumerable<OpenXmlElement> elements) => elements
        .SelectMany(element => element.Descendants().Prepend(element))
        .SelectMany(element => element.GetAttributes())
        .Where(attribute => attribute is { LocalName: "id", NamespaceUri: WORDPROCESSING_NAMESPACE })
        .Select(attribute => int.TryParse(attribute.Value, NumberStyles.Integer, CultureInfo.InvariantCulture, out var id) ? id : 0)
        .DefaultIfEmpty(0)
        .Max();
}