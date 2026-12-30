using AIStudio.Tools.Mathematics;
using AIStudio.Tools.Tables;

namespace AIStudio.Tools.CalculationResults;

/// <summary>
/// The limits of stored calculation results.
/// </summary>
public static class CalculationResultLimits
{
    /// <summary>
    /// How many rows of a table are stored at most: as many as an Excel file holds below its header.
    /// </summary>
    public const int MAX_TABLE_ROWS = WorkbookCells.MAX_ROWS - 1;

    /// <summary>
    /// How many columns a table may have to be stored.
    /// </summary>
    public const int MAX_TABLE_COLUMNS = 50;

    /// <summary>
    /// The largest file of a single result, in megabytes.
    /// </summary>
    /// <remarks>
    /// Every table of numbers within MAX_TABLE_ROWS and MAX_TABLE_COLUMNS fits: the largest one takes about 1,030 MB when
    /// each number has 15 digits, and less than 1,270 MB when each has a sign and the longest exponent as well. Only long
    /// texts take up more. A matrix of 1,000 by 1,000 with 15 digits for each entry takes about 20 MB.<br/><br/>
    /// A version of AI Studio with a lower limit would call a larger file damaged, so consider before you raise the limit
    /// that organizations update late.
    /// </remarks>
    public const int MAX_FILE_MEGABYTES = 1_300;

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
    public const int MAX_GIGABYTES_PER_PLACE = 5;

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