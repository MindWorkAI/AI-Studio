using AIStudio.Tools.TextSearch;

namespace AIStudio.Tools.Mathematics.Formulas;

/// <summary>
/// Finds the formulas of the formula book which fit what a model is looking for.
/// </summary>
/// <remarks>
/// It searches the names and the search words of the formulas, not their descriptions: these hold words of every kind,
/// so somebody who looks for a law of physics would get a formula whose description mentions the tax law, instead of
/// hearing that the book has none. The book never changes while the app runs, so one index serves all searches.
/// </remarks>
public static class FormulaSearch
{
    /// <summary>
    /// The most formulas a search finds by their words. A query which names formulas finds as many as it names.
    /// </summary>
    private const int MAX_HITS = 8;

    private static readonly WordSearchIndex INDEX = new(FormulaBook.ALL.Select(formula => new WordSearchEntry
    {
        Id = formula.Id,
        Name = formula.Id,
        Texts = [new(1, [formula.Name, ..formula.SearchWords])],
    }));

    /// <summary>
    /// Finds the formulas which fit a query, the best one first.
    /// </summary>
    /// <param name="query">The IDs of formulas, or words which describe what is wanted, in English or German.</param>
    /// <returns>The formulas. Empty when no word of the query names one.</returns>
    public static IReadOnlyList<Formula> Search(string query)
    {
        var queryWords = SearchWords.Split(query);
        return INDEX.Search(query, MAX_HITS).Select(FormulaBook.Find).OfType<Formula>().OrderByDescending(formula => IsCalled(formula, queryWords)).ToList();
    }

    /// <summary>
    /// Whether the query is one of the names of a formula, and not only a part of one.
    /// </summary>
    /// <remarks>
    /// Such a formula comes first: "Barwert" is the present value, although the names of the annuities hold the word as
    /// well. The ranking alone cannot tell, since a word counts less the more names a formula has.
    /// </remarks>
    private static bool IsCalled(Formula formula, IReadOnlyList<string> queryWords) => formula.SearchWords.Prepend(formula.Name).Any(name => SearchWords.Split(name).SequenceEqual(queryWords));
}