namespace AIStudio.Tools.CalculationResults;

/// <summary>
/// Why a calculation result was not stored.
/// </summary>
public enum NotStoredReason
{
    /// <summary>
    /// The result was stored.
    /// </summary>
    NONE = 0,

    /// <summary>
    /// Its file would exceed CalculationResultLimits.MAX_FILE_BYTES.
    /// </summary>
    TOO_LARGE,

    /// <summary>
    /// Together with the results the conversation has already, it would exceed CalculationResultLimits.MAX_BYTES_PER_PLACE.
    /// </summary>
    NO_ROOM_LEFT,

    /// <summary>
    /// It is a table with more columns than CalculationResultLimits.MAX_TABLE_COLUMNS.
    /// </summary>
    TOO_MANY_COLUMNS,

    /// <summary>
    /// The file could not be written, e.g., since the disk is full.
    /// </summary>
    NOT_WRITABLE,
}