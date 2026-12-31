namespace AIStudio.Tools.TextSearch;

/// <summary>
/// Finds the entries which fit what a model is looking for.
/// </summary>
/// <remarks>
/// A query which names entries finds exactly these. Any other query is ranked by BM25, the common way to rank texts by
/// their words: a word counts more the fewer entries it appears at, and the more important the place where it stands.
/// The index is meant for short texts and at most a few hundred entries, such as the tools of a request.
/// </remarks>
public sealed class WordSearchIndex
{
    /// <summary>
    /// How close an entry has to come to the best one to be found as well.
    /// </summary>
    private const double MINIMUM_SHARE_OF_BEST_SCORE = 0.5;

    /// <summary>
    /// How much a word counts which only begins like one of the entries, or the other way around, such as "Mailsuche".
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
    /// How much a long text counts against an entry, see BM25. Less than the usual 0.75: a tool with many parameters
    /// needs a long description, and fits a query no worse for it.
    /// </summary>
    private const double LENGTH_NORMALIZATION = 0.5;

    private readonly IReadOnlyList<IndexedEntry> entries;
    private readonly Dictionary<string, int> numberOfEntriesByWord = new(StringComparer.Ordinal);
    private readonly double averageLength;

    public WordSearchIndex(IEnumerable<WordSearchEntry> entries)
    {
        this.entries = entries.Select(entry => new IndexedEntry(entry)).ToList();
        foreach (var word in this.entries.SelectMany(entry => entry.WeightsByWord.Keys))
            this.numberOfEntriesByWord[word] = this.numberOfEntriesByWord.GetValueOrDefault(word) + 1;

        this.averageLength = this.entries.Count is 0 ? 0 : this.entries.Average(entry => entry.Length);
    }

    /// <summary>
    /// Finds the entries which fit a query, the best one first.
    /// </summary>
    /// <param name="query">The names of entries, or words which describe what is wanted.</param>
    /// <param name="maxHits">The most entries to find by their words. A query which names entries finds as many as it names.</param>
    /// <returns>The IDs of the entries found. Empty when no word of the query says anything about an entry.</returns>
    public IReadOnlyList<string> Search(string query, int maxHits)
    {
        var namedIds = this.FindNamedEntries(query);
        return namedIds.Count > 0 ? namedIds : this.Rank(query, maxHits);
    }

    /// <summary>
    /// Finds the entries which a query calls by their names, in the order in which it names them.
    /// </summary>
    /// <remarks>
    /// Some names are ordinary words, such as "calculate". On its own, or next to an unmistakable name such as
    /// "read_file", such a word names its entry. Within a sentence it does not: "calculate the derivative" would find
    /// the tool Calculate, and miss the one which knows derivatives.
    /// </remarks>
    private IReadOnlyList<string> FindNamedEntries(string query)
    {
        var parts = query.Split([' ', '\t', '\r', '\n', ',', ';', ':', '.', '!', '?', '`', '\'', '"', '(', ')', '[', ']', '{', '}', '/', '|', '+', '&'], StringSplitOptions.RemoveEmptyEntries);
        var namedEntries = parts
            .Select(part => this.entries.FirstOrDefault(entry => entry.Name.Equals(part, StringComparison.OrdinalIgnoreCase)))
            .OfType<IndexedEntry>()
            .DistinctBy(entry => entry.Id, StringComparer.Ordinal)
            .ToList();

        if (namedEntries.Count is 0)
            return [];

        var isUnmistakable = namedEntries.Any(entry => !entry.Name.All(char.IsLetter));
        var saysNothingElse = parts.All(part => namedEntries.Any(entry => entry.Name.Equals(part, StringComparison.OrdinalIgnoreCase)) || SearchWords.Split(part).Count is 0);
        return isUnmistakable || saysNothingElse ? namedEntries.Select(entry => entry.Id).ToList() : [];
    }

    private IReadOnlyList<string> Rank(string query, int maxHits)
    {
        var queryWords = SearchWords.Split(query).Distinct(StringComparer.Ordinal).ToList();
        var ranked = this.entries
            .Select(entry => new { entry.Id, Score = queryWords.Sum(word => this.Score(entry, word)) })
            .Where(hit => hit.Score > 0)
            .OrderByDescending(hit => hit.Score)
            .ThenBy(hit => hit.Id, StringComparer.Ordinal)
            .Take(maxHits)
            .ToList();

        return ranked.Where(hit => hit.Score >= ranked[0].Score * MINIMUM_SHARE_OF_BEST_SCORE).Select(hit => hit.Id).ToList();
    }

    /// <summary>
    /// How much one word of the query says for an entry.
    /// </summary>
    private double Score(IndexedEntry entry, string queryWord)
    {
        if (this.numberOfEntriesByWord.ContainsKey(queryWord))
            return this.ScoreKnownWord(entry, queryWord);

        // A word no entry knows may still begin like one: German joins words, and English derives them.
        var best = 0.0;
        foreach (var word in entry.WeightsByWord.Keys)
            if (Math.Min(word.Length, queryWord.Length) >= MINIMUM_SAME_BEGINNING && (word.StartsWith(queryWord, StringComparison.Ordinal) || queryWord.StartsWith(word, StringComparison.Ordinal)))
                best = Math.Max(best, WEIGHT_SAME_BEGINNING * this.ScoreKnownWord(entry, word));

        return best;
    }

    private double ScoreKnownWord(IndexedEntry entry, string word)
    {
        if (!entry.WeightsByWord.TryGetValue(word, out var weight))
            return 0;

        var numberOfEntries = this.numberOfEntriesByWord[word];
        var rarity = Math.Log(1 + (this.entries.Count - numberOfEntries + 0.5) / (numberOfEntries + 0.5));
        return rarity * weight * (TERM_SATURATION + 1) / (weight + TERM_SATURATION * (1 - LENGTH_NORMALIZATION + LENGTH_NORMALIZATION * entry.Length / this.averageLength));
    }

    /// <summary>
    /// One entry with the words of its texts, each with the weight of the places where it stands.
    /// </summary>
    private sealed class IndexedEntry
    {
        public IndexedEntry(WordSearchEntry entry)
        {
            this.Id = entry.Id;
            this.Name = entry.Name;
            foreach (var (weight, texts) in entry.Texts)
                this.Add(texts, weight);
        }

        public string Id { get; }

        public string Name { get; }

        public Dictionary<string, double> WeightsByWord { get; } = new(StringComparer.Ordinal);

        public double Length { get; private set; }

        private void Add(IEnumerable<string> texts, double weight)
        {
            foreach (var word in texts.SelectMany(SearchWords.Split))
            {
                this.WeightsByWord[word] = this.WeightsByWord.GetValueOrDefault(word) + weight;
                this.Length += weight;
            }
        }
    }
}