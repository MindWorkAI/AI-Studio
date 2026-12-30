using AIStudio.Tools.CalculationResults;

namespace AIStudio.Tools.ToolCallingSystem.ToolCallingImplementations.Mathematics;

/// <summary>
/// A vector or a matrix of an answer which is too long to be copied into the next call, so that it belongs into a file of its own.
/// </summary>
/// <param name="Name">What it is to the call, see NewCalculationResult.Name.</param>
/// <param name="NotStoredIssue">What the model has to know when it was not stored. The reason follows, see NotStoredReason.</param>
/// <param name="Kind">Whether it is a vector or a matrix.</param>
/// <param name="Entries">Its exact entries, row by row.</param>
/// <param name="ColumnCount">Its number of columns; 1 for a vector.</param>
/// <param name="Decimals">The decimals of all entries, in the same order; empty with variables.</param>
/// <param name="Digits">How many significant digits every decimal has for certain.</param>
/// <param name="Condition">Where it holds; null when it holds everywhere, or when nothing is known about it.</param>
internal sealed record StorablePart(string Name, string NotStoredIssue, CalculationResultKind Kind, IReadOnlyList<string> Entries, int ColumnCount, IReadOnlyList<string> Decimals, int Digits, string? Condition)
{
    /// <summary>
    /// The rows for the store, with exact entries and, where there are any, their decimals.
    /// </summary>
    public IEnumerable<CalculationResultRow> Rows => this.Entries.Chunk(this.ColumnCount).Select((entries, row) => new CalculationResultRow
    {
        Exact = [..entries],
        Decimals = this.Decimals.Count > 0 ? [..this.Decimals.Skip(row * this.ColumnCount).Take(this.ColumnCount)] : null,
    });
}