namespace AIStudio.Tools.CalculationResults;

/// <summary>
/// The limits of stored calculation results.
/// </summary>
public static class CalculationResultLimits
{
    /// <summary>
    /// The largest file of a single result, in bytes.
    /// </summary>
    /// <remarks>
    /// A vector with 100 entries takes a few kilobytes, and a matrix of 20 by 20 whose entries are long fractions about
    /// 100. Larger results come with tools which compute numerically; whoever adds one measures them and raises the limit.
    /// </remarks>
    public const int MAX_FILE_BYTES = 1_048_576;
}