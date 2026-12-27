namespace AIStudio.Tools.CalculationResults;

/// <summary>
/// Where the calculation results of a conversation lie, and which of them it knows.
/// </summary>
/// <remarks>
/// The store takes folders, numbers, and known results from here only, so that it works for everything which has
/// results of its own. For a chat, see ChatCalculationResults.
/// </remarks>
public interface ICalculationResultPlace
{
    /// <summary>
    /// The folder which takes new results. The store creates it when it is missing.
    /// </summary>
    public string DirectoryForNewResults { get; }

    /// <summary>
    /// All folders which may hold results, in the order in which they are searched.
    /// </summary>
    public IReadOnlyList<string> Directories { get; }

    /// <summary>
    /// The highest number given to a result so far, also after the result is gone.
    /// </summary>
    public ulong LastNumber { get; set; }

    /// <summary>
    /// The results which tools may compute with.
    /// </summary>
    /// <returns>The results, the oldest first.</returns>
    public IReadOnlyList<StoredCalculationResult> FindResults();
}