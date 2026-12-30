using AIStudio.Tools.Mathematics;

namespace AIStudio.Tools.CalculationResults;

/// <summary>
/// The limits of stored calculation results.
/// </summary>
public static class CalculationResultLimits
{
    /// <summary>
    /// The largest file of a single result, in megabytes.
    /// </summary>
    /// <remarks>
    /// A matrix of 1,000 by 1,000 with 15 digits for each entry takes about 20 MB, and one of 1,500 by 1,500 with complex
    /// entries almost 100 MB. A version of AI Studio with a lower limit would call such a file damaged, so consider before
    /// you raise it that organizations update late.
    /// </remarks>
    public const int MAX_FILE_MEGABYTES = 100;

    /// <summary>
    /// The largest file of a single result, in bytes.
    /// </summary>
    public const long MAX_FILE_BYTES = MAX_FILE_MEGABYTES * 1_048_576L;

    /// <summary>
    /// How much the results of a conversation may take up together, in gigabytes.
    /// </summary>
    /// <remarks>
    /// A backup takes the results along with the chats, and so does a copy of a chat.
    /// </remarks>
    public const int MAX_GIGABYTES_PER_PLACE = 1;

    /// <summary>
    /// How much the results of a conversation may take up together, in bytes.
    /// </summary>
    public const long MAX_BYTES_PER_PLACE = MAX_GIGABYTES_PER_PLACE * 1_073_741_824L;

    /// <summary>
    /// The longest text within a result, such as an exact entry or its condition, in characters.
    /// </summary>
    /// <remarks>
    /// The tools write none which is longer, see MathFormatting.EnsureLength. A longer one comes from somebody who changed
    /// the file, and would fill the context of the model on its own.
    /// </remarks>
    public const int MAX_TEXT_LENGTH = MathLimits.MAX_RESULT_LENGTH;
}