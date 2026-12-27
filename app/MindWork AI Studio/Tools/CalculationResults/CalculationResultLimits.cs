using AIStudio.Tools.Mathematics;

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

    /// <summary>
    /// The longest text within a result, such as an exact entry or its condition, in characters.
    /// </summary>
    /// <remarks>
    /// The tools write none which is longer, see MathFormatting.EnsureLength. A longer one comes from somebody who changed
    /// the file, and would fill the context of the model on its own.
    /// </remarks>
    public const int MAX_TEXT_LENGTH = MathLimits.MAX_RESULT_LENGTH;
}