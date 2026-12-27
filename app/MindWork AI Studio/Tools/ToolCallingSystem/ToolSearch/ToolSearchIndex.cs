namespace AIStudio.Tools.ToolCallingSystem.ToolSearch;

/// <summary>
/// Finds the tools which fit what the model is looking for.
/// </summary>
/// <remarks>
/// A query which names tools finds exactly these. Any other query is ranked by BM25, the common way to rank texts by
/// their words: a word counts more the fewer tools it appears at, and the more important the place where it stands. The
/// tools of one request are few and their texts short, so the index is built for each search and never kept: which
/// tools a request reaches, and in which language the app names them, may change from one search to the next.
/// </remarks>
public sealed class ToolSearchIndex
{
    /// <summary>
    /// The most tools a search finds by their words. A query which names tools finds as many as it names.
    /// </summary>
    public const int MAX_HITS = 5;

    /// <summary>
    /// How close a tool has to come to the best one to be found as well.
    /// </summary>
    private const double MINIMUM_SHARE_OF_BEST_SCORE = 0.5;

    private const double WEIGHT_NAME = 3;
    private const double WEIGHT_DESCRIPTION = 1;
    private const double WEIGHT_COLLECTION = 0.5;

    /// <summary>
    /// How much a word counts which only begins like one of the tools, or the other way around, such as "Mailsuche".
    /// </summary>
    private const double WEIGHT_SAME_BEGINNING = 0.5;

    /// <summary>
    /// How many letters two words have to share at their beginning to count as related.
    /// </summary>
    private const int MINIMUM_SAME_BEGINNING = 4;

    /// <summary>
    /// How fast further occurrences of a word stop counting, see BM25.
    /// </summary>
    private const double TERM_SATURATION = 1.2;

    /// <summary>
    /// How much a long text counts against a tool, see BM25. Less than the usual 0.75: a tool with many parameters
    /// needs a long description, and fits a query no worse for it.
    /// </summary>
    private const double LENGTH_NORMALIZATION = 0.5;

    private readonly IReadOnlyList<IndexedTool> tools;
    private readonly Dictionary<string, int> numberOfToolsByWord = new(StringComparer.Ordinal);
    private readonly double averageLength;

    public ToolSearchIndex(IEnumerable<ToolSearchEntry> entries)
    {
        this.tools = entries.Select(entry => new IndexedTool(entry)).ToList();
        foreach (var word in this.tools.SelectMany(tool => tool.WeightsByWord.Keys))
            this.numberOfToolsByWord[word] = this.numberOfToolsByWord.GetValueOrDefault(word) + 1;

        this.averageLength = this.tools.Count is 0 ? 0 : this.tools.Average(tool => tool.Length);
    }

    /// <summary>
    /// Finds the tools which fit a query, the best one first.
    /// </summary>
    /// <param name="query">The names of tools, or what the model wants to do.</param>
    /// <returns>The IDs of the tools found. Empty when no word of the query says anything about a tool.</returns>
    public IReadOnlyList<string> Search(string query)
    {
        var namedToolIds = this.FindNamedTools(query);
        return namedToolIds.Count > 0 ? namedToolIds : this.Rank(query);
    }

    /// <summary>
    /// Finds the tools which a query calls by their names, in the order in which it names them.
    /// </summary>
    /// <remarks>
    /// Some names are ordinary words, such as "calculate". On its own, or next to an unmistakable name such as
    /// "read_file", such a word names its tool. Within a sentence it does not: "calculate the derivative" would find
    /// Calculate, and miss the tool which knows derivatives.
    /// </remarks>
    private IReadOnlyList<string> FindNamedTools(string query)
    {
        var parts = query.Split([' ', '\t', '\r', '\n', ',', ';', ':', '.', '!', '?', '`', '\'', '"', '(', ')', '[', ']', '{', '}', '/', '|', '+', '&'], StringSplitOptions.RemoveEmptyEntries);
        var namedTools = parts
            .Select(part => this.tools.FirstOrDefault(tool => tool.Entry.FunctionName.Equals(part, StringComparison.OrdinalIgnoreCase)))
            .OfType<IndexedTool>()
            .DistinctBy(tool => tool.Entry.ToolId, StringComparer.Ordinal)
            .ToList();

        if (namedTools.Count is 0)
            return [];

        var isUnmistakable = namedTools.Any(tool => !tool.Entry.FunctionName.All(char.IsLetter));
        var saysNothingElse = parts.All(part => namedTools.Any(tool => tool.Entry.FunctionName.Equals(part, StringComparison.OrdinalIgnoreCase)) || ToolSearchWords.Split(part).Count is 0);
        return isUnmistakable || saysNothingElse ? namedTools.Select(tool => tool.Entry.ToolId).ToList() : [];
    }

    private IReadOnlyList<string> Rank(string query)
    {
        var queryWords = ToolSearchWords.Split(query).Distinct(StringComparer.Ordinal).ToList();
        var ranked = this.tools
            .Select(tool => new { tool.Entry.ToolId, Score = queryWords.Sum(word => this.Score(tool, word)) })
            .Where(hit => hit.Score > 0)
            .OrderByDescending(hit => hit.Score)
            .ThenBy(hit => hit.ToolId, StringComparer.Ordinal)
            .Take(MAX_HITS)
            .ToList();

        return ranked.Where(hit => hit.Score >= ranked[0].Score * MINIMUM_SHARE_OF_BEST_SCORE).Select(hit => hit.ToolId).ToList();
    }

    /// <summary>
    /// How much one word of the query says for a tool.
    /// </summary>
    private double Score(IndexedTool tool, string queryWord)
    {
        if (this.numberOfToolsByWord.ContainsKey(queryWord))
            return this.ScoreKnownWord(tool, queryWord);

        // A word no tool knows may still begin like one: German joins words, and English derives them.
        var best = 0.0;
        foreach (var word in tool.WeightsByWord.Keys)
            if (Math.Min(word.Length, queryWord.Length) >= MINIMUM_SAME_BEGINNING && (word.StartsWith(queryWord, StringComparison.Ordinal) || queryWord.StartsWith(word, StringComparison.Ordinal)))
                best = Math.Max(best, WEIGHT_SAME_BEGINNING * this.ScoreKnownWord(tool, word));

        return best;
    }

    private double ScoreKnownWord(IndexedTool tool, string word)
    {
        if (!tool.WeightsByWord.TryGetValue(word, out var weight))
            return 0;

        var numberOfTools = this.numberOfToolsByWord[word];
        var rarity = Math.Log(1 + (this.tools.Count - numberOfTools + 0.5) / (numberOfTools + 0.5));
        return rarity * weight * (TERM_SATURATION + 1) / (weight + TERM_SATURATION * (1 - LENGTH_NORMALIZATION + LENGTH_NORMALIZATION * tool.Length / this.averageLength));
    }

    /// <summary>
    /// One tool with the words of its texts, each with the weight of the places where it stands.
    /// </summary>
    private sealed class IndexedTool
    {
        public IndexedTool(ToolSearchEntry entry)
        {
            this.Entry = entry;
            this.Add([entry.FunctionName, ..entry.DisplayNames], WEIGHT_NAME);
            this.Add(entry.Descriptions, WEIGHT_DESCRIPTION);
            this.Add(entry.CollectionTexts, WEIGHT_COLLECTION);
        }

        public ToolSearchEntry Entry { get; }

        public Dictionary<string, double> WeightsByWord { get; } = new(StringComparer.Ordinal);

        public double Length { get; private set; }

        private void Add(IEnumerable<string> texts, double weight)
        {
            foreach (var word in texts.SelectMany(ToolSearchWords.Split))
            {
                this.WeightsByWord[word] = this.WeightsByWord.GetValueOrDefault(word) + weight;
                this.Length += weight;
            }
        }
    }
}