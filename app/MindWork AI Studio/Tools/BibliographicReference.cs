using System.Text.Json.Serialization;

namespace AIStudio.Tools;

/// <summary>
/// What somebody needs to cite a source, such as a scientific paper.
/// </summary>
/// <remarks>
/// Stored with the chat as single facts, so that nobody ever has to read them back from a finished citation. It holds what
/// a database said, and nothing translated: how a citation looks is decided when it is shown, see
/// BibliographicReferenceFormatter.<br/><br/>
///
/// Whoever fills a reference filters the texts which others wrote for prompt injections before, as with the title of a
/// source. What is null is unknown and is not stored, so a reference may get further properties later, and older chats
/// simply lack them. The properties have setters rather than being init-only, since the source generation of
/// System.Text.Json would reset those missing in the JSON, see JsonDefaultsTests.
/// </remarks>
public sealed record BibliographicReference
{
    /// <summary>
    /// What the address of the source leads to.
    /// </summary>
    public BibliographicReferenceType Type { get; set; }

    /// <summary>
    /// The title, without the parts the AI read, which the title of the source names as well.
    /// </summary>
    public string Title { get; set; } = string.Empty;

    /// <summary>
    /// The names of the first authors, as the database writes them. Nobody can split a name into its parts reliably.
    /// </summary>
    public IReadOnlyList<string> Authors { get; set; } = [];

    /// <summary>
    /// How many authors there are in all. Large experiments have thousands, of which Authors names only the first ones.
    /// </summary>
    public int AuthorCount { get; set; }

    /// <summary>
    /// The year in which the work first appeared.
    /// </summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public int? Year { get; set; }

    /// <summary>
    /// The ID at arXiv without its version, e.g., <c>2305.06983</c> or <c>hep-th/9711200</c>.
    /// </summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? ArxivId { get; set; }

    /// <summary>
    /// The version which the address of the source leads to, as its database counts, e.g., <c>2</c> for the second one.
    /// </summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? Version { get; set; }

    /// <summary>
    /// Where the work was published, such as a journal with volume and pages, in the words of the database.
    /// </summary>
    /// <remarks>
    /// That may be another version than the one the source leads to: for a preprint, it is the one the journal published.
    /// </remarks>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? Venue { get; set; }

    /// <summary>
    /// The DOI, without an address in front of it. For a preprint, it names the version which Venue published.
    /// </summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? Doi { get; set; }

    /// <summary>
    /// The web address of the license.
    /// </summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? License { get; set; }

    /// <summary>
    /// Fills in what this reference does not know yet.
    /// </summary>
    /// <remarks>
    /// What is known stays, so that a citation never changes once the user has seen it. The authors and their number belong
    /// together.
    /// </remarks>
    /// <param name="other">Another reference to the same source.</param>
    /// <returns>The completed reference. This one stays as it is.</returns>
    public BibliographicReference CompleteWith(BibliographicReference other) => this with
    {
        Type = this.Type is BibliographicReferenceType.UNKNOWN ? other.Type : this.Type,
        Title = this.Title.Length > 0 ? this.Title : other.Title,
        Authors = this.Authors.Count > 0 ? this.Authors : other.Authors,
        AuthorCount = this.Authors.Count > 0 ? this.AuthorCount : other.AuthorCount,
        Year = this.Year ?? other.Year,
        ArxivId = this.ArxivId ?? other.ArxivId,
        Version = this.Version ?? other.Version,
        Venue = this.Venue ?? other.Venue,
        Doi = this.Doi ?? other.Doi,
        License = this.License ?? other.License,
    };
}