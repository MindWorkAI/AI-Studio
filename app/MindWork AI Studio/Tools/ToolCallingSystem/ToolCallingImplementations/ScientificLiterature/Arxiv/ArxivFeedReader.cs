using System.Globalization;
using System.Text.RegularExpressions;
using System.Xml;
using System.Xml.Linq;

namespace AIStudio.Tools.ToolCallingSystem.ToolCallingImplementations.ScientificLiterature.Arxiv;

/// <summary>
/// Reads the answers of the API of arXiv, which are Atom feeds.
/// </summary>
/// <remarks>
/// Comments and affiliations stay behind: nobody needs them to find, judge, or cite a paper, and authors write into them
/// whatever they like.
/// </remarks>
internal static partial class ArxivFeedReader
{
    private static readonly XNamespace ATOM = "http://www.w3.org/2005/Atom";
    private static readonly XNamespace ARXIV = "http://arxiv.org/schemas/atom";
    private static readonly XNamespace OPEN_SEARCH = "http://a9.com/-/spec/opensearch/1.1/";

    private static readonly XmlReaderSettings READER_SETTINGS = new()
    {
        DtdProcessing = DtdProcessing.Prohibit,
        XmlResolver = null,
        CloseInput = true,
    };

    /// <summary>
    /// Reads the papers of an answer.
    /// </summary>
    /// <param name="xml">The body of the answer.</param>
    /// <returns>The papers, and how many match the query.</returns>
    /// <exception cref="FormatException">The answer is no feed of papers, or arXiv describes an error in it.</exception>
    public static PublicationSearchResult Read(string xml)
    {
        XElement feed;
        try
        {
            using var reader = XmlReader.Create(new StringReader(xml), READER_SETTINGS);
            feed = XDocument.Load(reader).Root ?? throw new FormatException("The answer is empty.");
        }
        catch (XmlException exception)
        {
            throw new FormatException("The answer is no XML document.", exception);
        }

        if (feed.Name != ATOM + "feed" || !int.TryParse(feed.Element(OPEN_SEARCH + "totalResults")?.Value, NumberStyles.None, CultureInfo.InvariantCulture, out var totalCount))
            throw new FormatException("The answer is no feed with search results.");

        List<Publication> papers = [];
        foreach (var entry in feed.Elements(ATOM + "entry"))
        {
            // An entry without the ID of a paper is how arXiv describes an error. Its text may repeat the query, so it goes into no message:
            if (!ArxivId.TryParse(ReadText(entry, ATOM + "id"), out var id))
                throw new FormatException("The answer holds an entry which is no paper.");

            papers.Add(ReadPaper(entry, id));
        }

        return new PublicationSearchResult(papers, totalCount);
    }

    private static Publication ReadPaper(XElement entry, ArxivId id)
    {
        var journal = ReadText(entry, ARXIV + "journal_ref");
        return new Publication
        {
            Id = id.ToString(),
            Address = id.AbstractAddress,
            Type = BibliographicReferenceType.PREPRINT,
            Title = ReadText(entry, ATOM + "title"),
            Authors = [..entry.Elements(ATOM + "author").Select(author => ReadText(author, ATOM + "name")).Where(name => name.Length > 0)],
            Year = DateTimeOffset.TryParse(ReadText(entry, ATOM + "published"), CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal, out var published) ? published.UtcDateTime.Year : null,
            Venue = journal.Length > 0 ? journal : null,

            // Authors may state several DOIs, such as that of an erratum, with a space between them:
            Doi = ReadText(entry, ARXIV + "doi").Split(' ', StringSplitOptions.RemoveEmptyEntries).FirstOrDefault(),
            ArxivId = id.Number,
            Version = id.Version?.ToString(CultureInfo.InvariantCulture),
            IsPreprint = journal.Length is 0,
            Abstract = ReadText(entry, ATOM + "summary"),
        };
    }

    /// <summary>
    /// Reads the text of an element, on a single line: the line breaks of a title or an abstract are only those of the form the authors filled in.
    /// </summary>
    private static string ReadText(XElement parent, XName name) => WhitespaceRegex().Replace(parent.Element(name)?.Value ?? string.Empty, " ").Trim();

    [GeneratedRegex(@"\s+")]
    private static partial Regex WhitespaceRegex();
}