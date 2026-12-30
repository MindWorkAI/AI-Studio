namespace AIStudio.Tools.CalculationResults;

/// <summary>
/// The exact entries of a stored result, see StoredResultArguments.ReadEntriesAsync. A numerical computation reads them as numbers instead.
/// </summary>
/// <param name="Rows">The entries of each row as the file spells them, not yet read as mathematics. A row of a vector has a single one.</param>
/// <param name="Origin">What the file says about the result as a whole, which holds for everything computed from it.</param>
public sealed record StoredResultEntries(IReadOnlyList<IReadOnlyList<string>> Rows, StoredResultOrigin Origin)
{
    /// <summary>
    /// The entries as those of a vector, for a result with a single column.
    /// </summary>
    public IReadOnlyList<string> VectorEntries => [..this.Rows.Select(row => row[0])];
}