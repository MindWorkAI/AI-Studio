namespace AIStudio.Tools.CalculationResults;

/// <summary>
/// The exact entries of a stored vector, see StoredResultArguments.ReadVectorAsync.
/// </summary>
/// <param name="Entries">The entries as the file spells them, not yet read as mathematics.</param>
/// <param name="Origin">What the file says about the vector as a whole, which holds for everything computed from it.</param>
public sealed record StoredVectorEntries(IReadOnlyList<string> Entries, StoredResultOrigin Origin);