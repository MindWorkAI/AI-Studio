namespace AIStudio.Tools.CalculationResults;

/// <summary>
/// Some rows of a stored result which follow each other.
/// </summary>
/// <param name="FirstRow">The number of the first one, from 1.</param>
/// <param name="Rows">The rows, at least one.</param>
internal sealed record StoredResultPage(int FirstRow, IReadOnlyList<CalculationResultRow> Rows);