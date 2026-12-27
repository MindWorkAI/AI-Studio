namespace AIStudio.Tools.Services.Indexing;

/// <summary>
/// What a run does with the stored index of a data source before it indexes anything, cf. EmbeddingEquivalenceCheck.Decide.
/// </summary>
/// <remarks>
/// HOLD comes first, so that a value nobody set never throws an index away.
/// </remarks>
internal enum StoredIndexDecision
{
    /// <summary>
    /// Keeps the index and ends the run, since nothing settled whether its vectors fit the current
    /// embedding provider. The next run checks again.
    /// </summary>
    HOLD,

    /// <summary>
    /// Throws the index away, so the run builds it anew.
    /// </summary>
    RESET,

    /// <summary>
    /// Keeps the index and its documents, and stores the current embedding settings with it, since
    /// the current embedding provider computes the stored vectors.
    /// </summary>
    ADOPT,

    /// <summary>
    /// Keeps the index as it is, since its embedding settings did not change.
    /// </summary>
    KEEP
}