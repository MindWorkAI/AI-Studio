namespace AIStudio.Models.Live;

/// <summary>
/// The context windows the configured providers last stated, as AI Studio keeps them between two runs.
/// </summary>
/// <remarks>
/// Only the numbers are kept, by the ID of the configured provider instance and then by the model,
/// named the way that instance names it. Everything else a listing carries is worked out again from
/// these, through ModelListing.For.
/// </remarks>
public sealed class StoredModelListings
{
    /// <summary>
    /// The version of this format. A file of another version is read as if there were none.
    /// </summary>
    public const int CURRENT_VERSION = 1;

    /// <summary>
    /// The version of the format the file was written in.
    /// </summary>
    public int Version { get; set; } = CURRENT_VERSION;

    /// <summary>
    /// Per configured provider instance, the window in tokens of each model it stated one for.
    /// </summary>
    public Dictionary<string, Dictionary<string, int>> Windows { get; set; } = new();
}