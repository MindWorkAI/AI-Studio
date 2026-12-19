namespace AIStudio.Tools.Services.Indexing;

/// <summary>
/// Keeps a run from removing a large part of a data source from the index without asking.
/// </summary>
/// <remarks>
/// Nothing on the disk or on a server is touched either way. But a document removed from the index
/// has to be embedded again should it come back, and much of a data source drops out at once for
/// reasons the user may not have meant: for a mailbox, a smaller folder or period was picked, a
/// folder was renamed on the server, or the server lists a folder as empty for a while. Embedding all
/// of that again costs money with a cloud provider and hours with a large data source, so the run
/// asks first.
///
/// A few documents are not worth a question, however large their share: a data source of fifty
/// documents is embedded again in no time. Nor is a small share of a large data source, such as the
/// mails of one day leaving the period. A few large documents are, though, when the data source
/// counts their chunks: a book of a thousand pages takes as long as hundreds of small files.
/// </remarks>
public static class IndexRemovalGuard
{
    /// <summary>
    /// How many documents a removal has to reach at least before anybody is asked.
    /// </summary>
    public const int MIN_REMOVAL_COUNT = 100;

    /// <summary>
    /// How many chunks a removal has to reach at least before anybody is asked, however few documents hold them.
    /// </summary>
    /// <remarks>
    /// Embedding 500 chunks again can take half an hour with a local model.
    /// </remarks>
    public const int MIN_REMOVED_CHUNK_COUNT = 500;

    /// <summary>
    /// Which share of the indexed documents, or of their chunks, a removal has to reach at least before anybody is asked.
    /// </summary>
    public const double MIN_REMOVAL_SHARE = 0.2;

    /// <summary>
    /// Whether a removal is large enough to ask about.
    /// </summary>
    /// <param name="indexedCount">How many the index holds.</param>
    /// <param name="removalCount">How many would go.</param>
    /// <param name="chunks">The chunks of the documents, or null when the data source does not count them.</param>
    /// <returns>True when the user has to agree first.</returns>
    public static bool IsMassRemoval(int indexedCount, int removalCount, IndexRemovalChunks? chunks = null)
    {
        if (removalCount >= MIN_REMOVAL_COUNT && removalCount >= indexedCount * MIN_REMOVAL_SHARE)
            return true;

        return chunks is not null && chunks.RemovalCount >= MIN_REMOVED_CHUNK_COUNT && chunks.RemovalCount >= chunks.IndexedCount * MIN_REMOVAL_SHARE;
    }

    /// <summary>
    /// Decides whether a run may remove what it found gone.
    /// </summary>
    /// <remarks>
    /// The user agrees to a number, not to whatever a run comes up with: an approval counts only for
    /// the very count which was held back and shown, cf. DataSourceEmbeddingService.ApprovePendingRemovalAsync.
    /// </remarks>
    /// <param name="indexedCount">How many the index holds.</param>
    /// <param name="removalCount">How many would go.</param>
    /// <param name="approvedCount">How many the user agreed to remove, or null when they agreed to nothing.</param>
    /// <param name="chunks">The chunks of the documents, or null when the data source does not count them.</param>
    /// <returns>The decision.</returns>
    public static IndexRemovalDecision Decide(int indexedCount, int removalCount, int? approvedCount, IndexRemovalChunks? chunks = null)
    {
        if (!IsMassRemoval(indexedCount, removalCount, chunks))
            return IndexRemovalDecision.PROCEED;

        return approvedCount == removalCount ? IndexRemovalDecision.PROCEED : IndexRemovalDecision.HOLD_BACK;
    }
}