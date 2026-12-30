using AIStudio.Tools.Mathematics;

namespace AIStudio.Tools.CalculationResults;

/// <summary>
/// What a stored result passes on to everything which is computed from it: where it holds, and how far it was checked.
/// </summary>
/// <param name="ResultId">The ID of the stored result, e.g., r1.</param>
/// <param name="Condition">Where the result holds; null when it holds everywhere, or when nothing is known about it.</param>
/// <param name="Verification">How far the result was checked. Nothing computed from it was checked any further.</param>
/// <param name="HasUnknownError">Whether the entries are decimals of which nobody knows how far they may be off, so that nobody knows it for certain about what is computed from them.</param>
public sealed record StoredResultOrigin(string ResultId, string? Condition, SymbolicVerification Verification, bool HasUnknownError = false);