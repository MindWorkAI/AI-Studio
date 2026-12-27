namespace AIStudio.Tools.Services.Indexing;

/// <summary>
/// How many chunks the index holds of a data source, and how many of them a removal would take.
/// </summary>
/// <remarks>
/// The chunks tell what embedding the removed documents again would cost, should they come back:
/// a few large files cost as much as thousands of small ones.
/// </remarks>
/// <param name="IndexedCount">How many chunks the index holds.</param>
/// <param name="RemovalCount">How many of them would go.</param>
public sealed record IndexRemovalChunks(long IndexedCount, long RemovalCount);