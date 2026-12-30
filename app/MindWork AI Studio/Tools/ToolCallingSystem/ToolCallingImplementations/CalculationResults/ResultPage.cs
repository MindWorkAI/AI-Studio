using PeterO.Numbers;

namespace AIStudio.Tools.ToolCallingSystem.ToolCallingImplementations.CalculationResults;

/// <summary>
/// Picks the entries of a stored result which one call of read_result returns, while the file is read row by row.
/// </summary>
/// <param name="request">What the call asks for.</param>
internal sealed class ResultPage(ReadResultRequest request)
{
    /// <summary>
    /// How many entries a call returns which asks for the largest or the smallest ones.
    /// </summary>
    public const int MAX_OUTERMOST_ENTRIES = 10;

    /// <summary>
    /// How long the entries of one call are together, in characters. A single longer one is returned alone.
    /// </summary>
    private const int MAX_CHARACTERS = 20_000;

    /// <summary>
    /// What an entry takes in the JSON of the answer besides its texts, such as the names of its properties.
    /// </summary>
    private const int CHARACTERS_AROUND_ENTRY = 50;

    private readonly string searchedText = WithoutSpaces(request.Value);

    private readonly List<ResultEntry> entries = [];

    private int characters;

    /// <summary>
    /// The entries to return, in the order to return them.
    /// </summary>
    public IReadOnlyList<ResultEntry> Entries => this.entries;

    /// <summary>
    /// The first entry which was left for another call; null when no further one matches.
    /// </summary>
    public int? NextPosition { get; private set; }

    /// <summary>
    /// How many entries of the whole result match, whether this call returns them or not.
    /// </summary>
    public int MatchCount { get; private set; }

    /// <summary>
    /// How many entries of the whole result could not be compared, since they have no real decimal.
    /// </summary>
    public int IncomparableCount { get; private set; }

    /// <summary>
    /// Whether some of the largest or smallest entries were left out, because the answer would be too long.
    /// </summary>
    public bool IsShortened { get; private set; }

    private bool TakesOutermostEntries => request.Selection is ResultEntrySelection.LARGEST or ResultEntrySelection.SMALLEST;

    private bool ComparesNumbers => this.TakesOutermostEntries || request.Selection is ResultEntrySelection.GREATER_THAN or ResultEntrySelection.LESS_THAN;

    /// <summary>
    /// Whether no further entry of the result makes a difference, so that the rest of the file need not be read.
    /// </summary>
    /// <remarks>
    /// A call which searches the entries never gets there, since it counts all of those which match.
    /// </remarks>
    /// <param name="row">The last row which was read, from 1.</param>
    public bool IsDecidedAfter(int row) => request.Selection switch
    {
        ResultEntrySelection.ALL or ResultEntrySelection.COLUMN => this.NextPosition is not null,
        ResultEntrySelection.ROW => row >= request.Line,
        _ => false,
    };

    /// <summary>
    /// Takes the next entry of the result.
    /// </summary>
    /// <param name="entry">The entry, which follows the one before.</param>
    public void Add(ResultEntry entry)
    {
        if (this.ComparesNumbers && entry.Number is null)
        {
            this.IncomparableCount++;
            return;
        }

        if (!this.Matches(entry))
            return;

        this.MatchCount++;
        if (entry.Position < request.From)
            return;

        if (this.TakesOutermostEntries)
            this.Rank(entry);
        else if (this.NextPosition is null && !this.TryTake(entry))
            this.NextPosition = entry.Position;
    }

    /// <summary>
    /// Ends the page, once the whole result was read.
    /// </summary>
    public void Complete()
    {
        if (!this.TakesOutermostEntries)
            return;

        ResultEntry[] ranked = [..this.entries];
        this.entries.Clear();
        this.IsShortened = !ranked.All(this.TryTake);
    }

    private bool Matches(ResultEntry entry) => request.Selection switch
    {
        ResultEntrySelection.ROW => entry.Row == request.Line,
        ResultEntrySelection.COLUMN => entry.Column == request.Line,
        ResultEntrySelection.TEXT => this.Contains(entry.Exact) || this.Contains(entry.Decimal),
        ResultEntrySelection.GREATER_THAN => entry.Number!.CompareTo(request.Number) > 0,
        ResultEntrySelection.LESS_THAN => entry.Number!.CompareTo(request.Number) < 0,
        _ => true,
    };

    private bool Contains(string? text) => text is not null && WithoutSpaces(text).Contains(this.searchedText, StringComparison.Ordinal);

    /// <summary>
    /// Keeps an entry when it belongs to the outermost ones so far. Of two equal entries, the first one goes first.
    /// </summary>
    private void Rank(ResultEntry entry)
    {
        var position = this.entries.FindIndex(other => this.IsFurtherOut(entry.Number!, other.Number!));
        this.entries.Insert(position < 0 ? this.entries.Count : position, entry);
        if (this.entries.Count > MAX_OUTERMOST_ENTRIES)
            this.entries.RemoveAt(MAX_OUTERMOST_ENTRIES);
    }

    private bool IsFurtherOut(EDecimal number, EDecimal other) => request.Selection is ResultEntrySelection.LARGEST ? number.CompareTo(other) > 0 : number.CompareTo(other) < 0;

    private bool TryTake(ResultEntry entry)
    {
        this.characters += CHARACTERS_AROUND_ENTRY + (entry.Exact?.Length ?? 0) + (entry.Decimal?.Length ?? 0);
        if (this.entries.Count > 0 && this.characters > MAX_CHARACTERS)
            return false;

        this.entries.Add(entry);
        return true;
    }

    private static string WithoutSpaces(string text) => text.Replace(" ", string.Empty, StringComparison.Ordinal);
}