namespace AIStudio.Tools.CalculationResults;

/// <summary>
/// The exact entries of a stored vector, see StoredResultArguments.ReadVectorAsync.
/// </summary>
/// <param name="Entries">The entries as the file spells them, not yet read as mathematics.</param>
/// <param name="Condition">Where the vector holds; null when it holds everywhere, or when nothing is known about it.</param>
public sealed record StoredVectorEntries(IReadOnlyList<string> Entries, string? Condition);