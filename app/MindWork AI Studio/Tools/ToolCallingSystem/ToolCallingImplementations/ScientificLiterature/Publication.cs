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
    /// What the address leads to, for whoever cites the publication, or UNKNOWN when the database does not say.
    /// </summary>
    /// <remarks>
    /// The model never learns it. Unlike IsPreprint, it does not depend on whether a journal published the work as well:
    /// what arXiv holds is the version of the authors all the same, and that is the one a model reads there.
    /// </remarks>
    public BibliographicReferenceType Type { get; set; }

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
    /// The ID at arXiv without its version, or null when the publication is not there.
    /// </summary>
    /// <remarks>
    /// Passes no filter, so the adapter of the database takes it from an ID it checked, as with the ID and the address.
    /// </remarks>
    public string? ArxivId { get; set; }

    /// <summary>
    /// The version which the address leads to, e.g., <c>2</c>, or null where a database keeps only one.
    /// </summary>
    /// <remarks>
    /// Passes no filter either, see ArxivId.
    /// </remarks>
    public string? Version { get; set; }

    /// <summary>
    /// Whether this is a preprint, i.e., a version of the authors for which the database names no journal. The model reads
    /// it to warn the user of what nobody may have reviewed.
    /// </summary>
    public bool IsPreprint { get; set; }

    /// <summary>
    /// The abstract, or an empty text when the database has none.
    /// </summary>
    public string Abstract { get; set; } = string.Empty;
}