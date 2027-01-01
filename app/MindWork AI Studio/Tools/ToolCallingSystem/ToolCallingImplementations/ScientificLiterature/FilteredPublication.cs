namespace AIStudio.Tools.ToolCallingSystem.ToolCallingImplementations.ScientificLiterature;

/// <summary>
/// A publication as a model may read it: filtered for prompt injections and shortened, see PublicationFilter.
/// </summary>
/// <param name="Publication">The publication. It names only the few authors which a model reads.</param>
/// <param name="CitedAuthors">The authors which the source of the publication names, filtered as well. A list of thousands is cut here, too.</param>
/// <param name="AuthorCount">How many authors the publication has in all.</param>
internal sealed record FilteredPublication(Publication Publication, IReadOnlyList<string> CitedAuthors, int AuthorCount)
{
    /// <summary>
    /// Names the publication in the sources of an answer, with what somebody needs to cite it.
    /// </summary>
    /// <param name="license">The web address of its license, or null when nobody knows it, as after a search at arXiv.</param>
    public Source ToSource(string? license = null) => new(this.Publication.Title.Length > 0 ? this.Publication.Title : this.Publication.Address, this.Publication.Address, SourceOrigin.TOOL)
    {
        Reference = new()
        {
            Type = this.Publication.Type,
            Title = this.Publication.Title,
            Authors = this.CitedAuthors,
            AuthorCount = this.AuthorCount,
            Year = this.Publication.Year,
            ArxivId = this.Publication.ArxivId,
            Version = this.Publication.Version,
            Venue = this.Publication.Venue,
            Doi = this.Publication.Doi,
            License = license,
        },
    };
}