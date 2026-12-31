using System.Globalization;

namespace AIStudio.Tools.ToolCallingSystem.ToolCallingImplementations.ScientificLiterature.Arxiv;

/// <summary>
/// Translates a search into the parameters of the API of arXiv.
/// </summary>
internal static class ArxivQuery
{
    /// <summary>
    /// The first and the last year of a period which is open on that side. Both ends have to be named.
    /// </summary>
    /// <remarks>
    /// The oldest papers are from the late 1980s, so the first year leaves out none.
    /// </remarks>
    private const int EARLIEST_YEAR = 1900;
    private const int LATEST_YEAR = 2100;

    /// <summary>
    /// Builds the parameters of a request which searches for papers.
    /// </summary>
    /// <param name="query">What to search for.</param>
    /// <returns>The parameters, as they stand behind the question mark of the address.</returns>
    public static string Build(PublicationQuery query)
    {
        var sortBy = query.Sort switch
        {
            PublicationSort.NEWEST => "submittedDate",
            _ => "relevance",
        };

        var firstResult = (query.Page - 1) * query.PageSize;
        return string.Create(CultureInfo.InvariantCulture, $"search_query={Uri.EscapeDataString(BuildSearchQuery(query))}&sortBy={sortBy}&sortOrder=descending&start={firstResult}&max_results={query.PageSize}");
    }

    /// <summary>
    /// Writes the search in the query language of arXiv.
    /// </summary>
    internal static string BuildSearchQuery(PublicationQuery query)
    {
        List<string> conditions = [..query.Terms.Select(term => $"all:{Quote(term)}")];
        if (query.Author is not null)
            conditions.Add($"au:{Quote(query.Author)}");

        // The date is that of the first version. It goes along with the year a paper has in the results:
        if (query.FromYear is not null || query.ToYear is not null)
            conditions.Add(string.Create(CultureInfo.InvariantCulture, $"submittedDate:[{query.FromYear ?? EARLIEST_YEAR:D4}01010000 TO {query.ToYear ?? LATEST_YEAR:D4}12312359]"));

        return string.Join(" AND ", conditions);
    }

    /// <summary>
    /// Puts a term into quotation marks, within which signs such as parentheses and colons have no meaning.
    /// </summary>
    /// <remarks>
    /// The terms hold no quotation marks, see PublicationQuery.Terms. A backslash could escape the closing one, and arXiv
    /// ignores it in a word anyway.
    /// </remarks>
    private static string Quote(string term) => $"\"{term.Replace('\\', ' ').Trim()}\"";
}