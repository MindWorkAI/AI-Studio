namespace AIStudio.Tools.Services.Indexing;

/// <summary>
/// Remembers which removal the runs of each data source held back, and whether the user agreed to it.
/// </summary>
/// <remarks>
/// Kept in memory only, for data sources whose runs find the whole removal anew each time, such as
/// local folders: after a restart, the next run finds the same files gone and asks again. A mailbox
/// keeps its removal in the index store instead, since its runs work in steps.
///
/// The user agrees to a number, cf. IndexRemovalGuard.Decide: a run which comes up with another one
/// holds its removal back anew, and the agreement is gone. Once a run may remove what it found gone,
/// whether the user agreed or the removal was too small to ask about, nothing is held back anymore.
/// An agreement which outlasts a pause or the deletion of its data source does no harm: it counts for
/// exactly the number which was held back, and a data source added anew gets an id of its own.
/// </remarks>
internal sealed class HeldBackRemovals
{
    private readonly Lock gate = new();
    private readonly Dictionary<string, HeldBackRemoval> removals = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>
    /// Decides whether a run may remove what it found gone, and remembers a removal it holds back.
    /// </summary>
    /// <param name="dataSourceId">The id of the data source.</param>
    /// <param name="indexedCount">How many documents the index holds.</param>
    /// <param name="removalCount">How many would go.</param>
    /// <param name="chunks">The chunks of the documents, or null when the data source does not count them.</param>
    /// <returns>The decision.</returns>
    public IndexRemovalDecision Decide(string dataSourceId, int indexedCount, int removalCount, IndexRemovalChunks? chunks = null)
    {
        lock (this.gate)
        {
            var approvedCount = this.removals.GetValueOrDefault(dataSourceId) is { IsApproved: true } approved ? approved.Count : (int?)null;
            var decision = IndexRemovalGuard.Decide(indexedCount, removalCount, approvedCount, chunks);
            if (decision is IndexRemovalDecision.HOLD_BACK)
                this.removals[dataSourceId] = new(removalCount, false);
            else
                this.removals.Remove(dataSourceId);

            return decision;
        }
    }

    /// <summary>
    /// Records that the user agreed to the removal held back for a data source.
    /// </summary>
    /// <param name="dataSourceId">The id of the data source.</param>
    /// <param name="removalCount">How many documents the user agreed to remove.</param>
    /// <returns>True when a removal of exactly this number was held back.</returns>
    public bool Approve(string dataSourceId, int removalCount)
    {
        lock (this.gate)
        {
            if (this.removals.GetValueOrDefault(dataSourceId) is not { } heldBack || heldBack.Count != removalCount)
                return false;

            this.removals[dataSourceId] = heldBack with { IsApproved = true };
            return true;
        }
    }

    /// <summary>
    /// A removal which waits for the user.
    /// </summary>
    /// <param name="Count">How many documents would go.</param>
    /// <param name="IsApproved">Whether the user agreed.</param>
    private sealed record HeldBackRemoval(int Count, bool IsApproved);
}