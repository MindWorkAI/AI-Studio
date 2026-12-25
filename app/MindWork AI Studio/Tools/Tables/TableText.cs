namespace AIStudio.Tools.Tables;

/// <summary>
/// The rows of a table as the text of a CSV or TSV file, see TableTextFormat.
/// </summary>
/// <remarks>
/// Each field is quoted and guarded against formulas for the separator of the file. A spreadsheet of another language
/// splits the file somewhere else, though, so the text gets a second look before it goes into a file, see
/// CsvWriter.GuardFormulas: at once for a new file, and for rows which follow others once it is known how those end, see
/// CsvTextEnd.
/// </remarks>
/// <param name="Rows">The rows, each with its line break.</param>
/// <param name="CheckedRowStarts">Where in the text a row begins with something which is no formula and has to stay as it is, such as the number of a column of numbers.</param>
internal sealed record TableText(string Rows, IReadOnlySet<int> CheckedRowStarts)
{
    /// <summary>
    /// The text as it goes into a file which holds nothing else.
    /// </summary>
    public string Guarded => CsvWriter.GuardFormulas(this.Rows, separatorsWithinQuotes: string.Empty, this.CheckedRowStarts);
}