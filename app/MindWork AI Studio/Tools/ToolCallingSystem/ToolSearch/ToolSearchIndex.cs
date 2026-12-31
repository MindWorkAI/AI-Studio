using AIStudio.Tools.TextSearch;

namespace AIStudio.Tools.ToolCallingSystem.ToolSearch;

/// <summary>
/// Finds the tools which fit what the model is looking for.
/// </summary>
/// <remarks>
/// WordSearchIndex does the search; this class decides what the texts of a tool count. The tools of one request are few
/// and their texts short, so the index is built for each search and never kept: which tools a request reaches, and in
/// which language the app names them, may change from one search to the next.
/// </remarks>
public sealed class ToolSearchIndex(IEnumerable<ToolSearchEntry> entries)
{
    /// <summary>
    /// The most tools a search finds by their words. A query which names tools finds as many as it names.
    /// </summary>
    public const int MAX_HITS = 5;

    private const double WEIGHT_NAME = 3;
    private const double WEIGHT_DESCRIPTION = 1;
    private const double WEIGHT_COLLECTION = 0.5;

    private readonly WordSearchIndex index = new(entries.Select(entry => new WordSearchEntry
    {
        Id = entry.ToolId,
        Name = entry.FunctionName,
        Texts =
        [
            new(WEIGHT_NAME, [entry.FunctionName, ..entry.DisplayNames]),
            new(WEIGHT_DESCRIPTION, entry.Descriptions),
            new(WEIGHT_COLLECTION, entry.CollectionTexts),
        ],
    }));

    /// <summary>
    /// Finds the tools which fit a query, the best one first.
    /// </summary>
    /// <param name="query">The names of tools, or what the model wants to do.</param>
    /// <returns>The IDs of the tools found. Empty when no word of the query says anything about a tool.</returns>
    public IReadOnlyList<string> Search(string query) => this.index.Search(query, MAX_HITS);
}