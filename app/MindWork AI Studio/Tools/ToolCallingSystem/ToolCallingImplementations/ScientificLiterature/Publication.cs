namespace AIStudio.Tools.ToolCallingSystem.ToolCallingImplementations.ScientificLiterature;

/// <summary>
/// A publication, such as a paper, as a database of scientific literature describes it.
/// </summary>
/// <remarks>
/// All texts are as the database sent them. Anybody may upload a paper and choose its title, so they pass the filter
/// against prompt injections with every use, before a model reads them; the cache stores them unfiltered as well, see
/// ScholarlyDocumentCache.<br/><br/>
///
/// Only what is listed here gets out of an answer of a database. An adapter leaves out e-mail addresses, comments, and
/// whatever else nobody needs to find, judge, or cite a publication.
/// </remarks>
internal sealed record Publication
{
    /// <summary>
    /// The ID which names this publication to the tools, with the prefix of its database, e.g., <c>arxiv:2305.06983v2</c>.
    /// </summary>
    /// <remarks>
    /// Where a database keeps several versions, the ID names one of them. The text behind it then never changes, neither in
    /// the cache nor between two parts of it which a model reads one after the other.
    /// </remarks>
    public string Id { get; set; } = string.Empty;

    /// <summary>
    /// The web address under which people find the publication, and which becomes the source below an answer.
    /// </summary>
    public string Address { get; set; } = string.Empty;

    /// <summary>
    /// The title.
    /// </summary>
    public string Title { get; set; } = string.Empty;

    /// <summary>
    /// The names of all authors, in the order of the publication.
    /// </summary>
    public IReadOnlyList<string> Authors { get; set; } = [];

    /// <summary>
    /// The year in which the publication first appeared, or null when the database does not say.
    /// </summary>
    public int? Year { get; set; }

    /// <summary>
    /// Where the publication appeared, such as a journal with volume and pages, or null when the database does not say.
    /// </summary>
    public string? Venue { get; set; }

    /// <summary>
    /// The DOI, without an address in front of it, or null when the database knows none.
    /// </summary>
    public string? Doi { get; set; }

    /// <summary>
    /// Whether this is a preprint, i.e., a version of the authors for which the database names no journal.
    /// </summary>
    public bool IsPreprint { get; set; }

    /// <summary>
    /// The abstract, or an empty text when the database has none.
    /// </summary>
    public string Abstract { get; set; } = string.Empty;
}