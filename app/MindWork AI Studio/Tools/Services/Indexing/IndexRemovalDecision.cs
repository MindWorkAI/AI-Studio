namespace AIStudio.Tools.Services.Indexing;

/// <summary>
/// Whether a run may remove the documents it found gone from the index.
/// </summary>
public enum IndexRemovalDecision
{
    /// <summary>
    /// The documents go: they are few, or the user agreed to exactly this removal.
    /// </summary>
    PROCEED,

    /// <summary>
    /// The documents stay in the index until the user decides, since rebuilding them would be costly.
    /// </summary>
    HOLD_BACK,
}