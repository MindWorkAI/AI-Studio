namespace AIStudio.Tools.ToolCallingSystem.ToolCallingImplementations.CalculationResults;

/// <summary>
/// Which entries of a stored result read_result returns; of a table, which of its rows.
/// </summary>
public enum ResultEntrySelection
{
    /// <summary>
    /// All of them.
    /// </summary>
    ALL,

    /// <summary>
    /// Those of a single row.
    /// </summary>
    ROW,

    /// <summary>
    /// Those of a single column.
    /// </summary>
    COLUMN,

    /// <summary>
    /// Those whose exact form or decimal contains a text.
    /// </summary>
    TEXT,

    /// <summary>
    /// Those above a number.
    /// </summary>
    GREATER_THAN,

    /// <summary>
    /// Those below a number.
    /// </summary>
    LESS_THAN,

    /// <summary>
    /// The largest ones, the largest first.
    /// </summary>
    LARGEST,

    /// <summary>
    /// The smallest ones, the smallest first.
    /// </summary>
    SMALLEST,
}