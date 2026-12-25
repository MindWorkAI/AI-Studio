using AIStudio.Tools.Tables;

namespace AIStudio.Tools.FileWriting;

/// <summary>
/// Follows a CSV or TSV text piece by piece and knows how it ends, so that rows can be added to it.
/// </summary>
/// <remarks>
/// CsvWriter.GuardFormulas keeps a spreadsheet from computing what a model wrote, but it takes a text for a whole file.
/// Rows which follow a file ending inside of a quoted field read differently: there, a quote closes the field, and a
/// formula which seemed to be a part of it becomes a field of its own. Like the guard, this class reads the text once for
/// each separator a spreadsheet may use.
/// </remarks>
internal sealed class CsvTextEnd
{
    private readonly CsvFieldState[] states = new CsvFieldState[CsvWriter.SEPARATORS_OF_SPREADSHEETS.Length];

    private bool isEmpty = true;
    private char lastCharacter;

    /// <summary>
    /// Reads the next piece of the text.
    /// </summary>
    /// <param name="text">The piece.</param>
    public void Read(ReadOnlySpan<char> text)
    {
        // A byte order mark at the beginning belongs to no field:
        if (this.isEmpty && text is ['\uFEFF', ..])
            text = text[1..];

        if (text.IsEmpty)
            return;

        this.isEmpty = false;
        this.lastCharacter = text[^1];
        for (var index = 0; index < this.states.Length; index++)
        {
            var state = this.states[index];
            foreach (var character in text)
                state = Next(state, character, CsvWriter.SEPARATORS_OF_SPREADSHEETS[index]);

            this.states[index] = state;
        }
    }

    /// <summary>
    /// Prepares rows to follow the text: they begin on a line of their own, and none of their fields computes as a formula.
    /// </summary>
    /// <param name="rows">The rows.</param>
    /// <returns>What to add to the text.</returns>
    public string Continue(string rows) => this.Continue(rows, "\n", checkedRowStarts: null);

    /// <summary>
    /// Prepares rows to follow the text, as the overload for a text does.
    /// </summary>
    /// <param name="rows">The rows.</param>
    /// <param name="rowEnd">The line break behind the rows of the text, for a last row which lacks one.</param>
    /// <returns>What to add to the text.</returns>
    public string Continue(TableText rows, string rowEnd) => this.Continue(rows.Rows, rowEnd, rows.CheckedRowStarts);

    /// <summary>
    /// Whether the text ends inside of a quoted field, so that rows added to it would become a part of that field.
    /// </summary>
    /// <param name="separator">The separator of the text, one of those a spreadsheet may use.</param>
    public bool IsWithinQuotes(char separator) => this.states[CsvWriter.SEPARATORS_OF_SPREADSHEETS.IndexOf(separator)] is CsvFieldState.QUOTED;

    private string Continue(string rows, string rowEnd, IReadOnlySet<int>? checkedRowStarts)
    {
        if (this.isEmpty)
            return CsvWriter.GuardFormulas(rows, separatorsWithinQuotes: string.Empty, checkedRowStarts);

        // Behind a line break, only a quoted field goes on:
        var separatorsWithinQuotes = string.Concat(CsvWriter.SEPARATORS_OF_SPREADSHEETS.Where(this.IsWithinQuotes));
        var guardedRows = CsvWriter.GuardFormulas(rows, separatorsWithinQuotes, checkedRowStarts);
        return this.lastCharacter is '\n' or '\r' ? guardedRows : $"{rowEnd}{guardedRows}";
    }

    private static CsvFieldState Next(CsvFieldState state, char character, char separator) => (state, character) switch
    {
        (CsvFieldState.AT_START, '"') => CsvFieldState.QUOTED,
        (CsvFieldState.QUOTED, '"') => CsvFieldState.AFTER_QUOTE,
        (CsvFieldState.QUOTED, _) => CsvFieldState.QUOTED,
        (CsvFieldState.AFTER_QUOTE, '"') => CsvFieldState.QUOTED,
        (_, '\r' or '\n') => CsvFieldState.AT_START,
        _ => character == separator ? CsvFieldState.AT_START : CsvFieldState.UNQUOTED,
    };
}