using AIStudio.Chat;
using AIStudio.Tools.Security;

namespace AIStudio.Tools.ToolCallingSystem.ToolCallingImplementations.ScientificLiterature;

/// <summary>
/// Filters prompt injections out of what a database says about publications.
/// </summary>
/// <remarks>
/// Anybody may upload a paper to a preprint server, with a title, authors, and an abstract of their choosing. So every one
/// of these texts passes the filter before a model reads it, in a tool result as well as in the list of sources. All
/// publications of one call go to the runtime in a single request, and the user hears of each publication once.<br/><br/>
///
/// The ID, the address, the ID at arXiv, and the version need no filter, since the adapter of the database builds them
/// itself, see IPublicationSearch.
/// </remarks>
internal static class PublicationFilter
{
    /// <summary>
    /// How many authors a model reads. Papers of large experiments have thousands.
    /// </summary>
    internal const int MAX_AUTHORS = 10;

    /// <summary>
    /// How many authors the source below an answer keeps, for whoever cites the publication. The chat stores them, so they
    /// are limited as well.
    /// </summary>
    internal const int MAX_CITED_AUTHORS = 100;

    /// <summary>
    /// How many characters of an abstract a model reads. Few are longer.
    /// </summary>
    internal const int MAX_ABSTRACT_CHARACTERS = 3_000;

    /// <summary>
    /// How many texts each publication contributes in front of its authors, whose number varies.
    /// </summary>
    private const int SINGLE_TEXT_COUNT = 4;

    /// <summary>
    /// Filters and shortens the texts of publications.
    /// </summary>
    /// <param name="guardService">Filters the texts.</param>
    /// <param name="publications">The publications, as the database described them.</param>
    /// <param name="reportingScope">The action the publications belong to.</param>
    /// <returns>The publications in the same order.</returns>
    public static async Task<IReadOnlyList<FilteredPublication>> FilterAsync(PromptInjectionGuardService guardService, IReadOnlyList<Publication> publications, PromptInjectionReportingScope? reportingScope)
    {
        if (publications.Count is 0)
            return [];

        List<PromptInjectionText> texts = [];
        var authorsOfPublications = publications.Select(publication => publication.Authors.Take(MAX_CITED_AUTHORS).ToList()).ToList();
        for (var index = 0; index < publications.Count; index++)
        {
            var publication = publications[index];
            var source = PromptInjectionSource.WebContent(publication.Address);
            texts.Add(new(publication.Title, source));
            texts.Add(new(publication.Abstract.Shorten(MAX_ABSTRACT_CHARACTERS), source));
            texts.Add(new(publication.Venue ?? string.Empty, source));
            texts.Add(PromptInjectionText.OfName(publication.Doi ?? string.Empty, source));
            texts.AddRange(authorsOfPublications[index].Select(author => new PromptInjectionText(author, source)));
        }

        var filteredTexts = await guardService.SanitizeAsync(texts, reportingScope);
        var filteredPublications = new List<FilteredPublication>(publications.Count);
        var offset = 0;
        for (var index = 0; index < publications.Count; index++)
        {
            var publication = publications[index];
            var filteredAuthorCount = authorsOfPublications[index].Count;
            List<string> citedAuthors = [..filteredTexts.Skip(offset + SINGLE_TEXT_COUNT).Take(filteredAuthorCount)];
            filteredPublications.Add(new(publication with
            {
                Title = filteredTexts[offset],
                Abstract = filteredTexts[offset + 1],
                Venue = publication.Venue is null ? null : filteredTexts[offset + 2],
                Doi = publication.Doi is null ? null : filteredTexts[offset + 3],
                Authors = [..citedAuthors.Take(MAX_AUTHORS)],
            }, citedAuthors, publication.Authors.Count));

            offset += SINGLE_TEXT_COUNT + filteredAuthorCount;
        }

        return filteredPublications;
    }
}