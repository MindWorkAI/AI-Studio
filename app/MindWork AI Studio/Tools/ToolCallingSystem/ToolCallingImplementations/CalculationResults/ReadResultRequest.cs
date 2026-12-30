using AIStudio.Tools.CalculationResults;

using PeterO.Numbers;

namespace AIStudio.Tools.ToolCallingSystem.ToolCallingImplementations.CalculationResults;

/// <summary>
/// What a call of read_result asks for.
/// </summary>
/// <param name="Result">The stored result.</param>
/// <param name="Selection">Which of its entries to return.</param>
/// <param name="Value">What the entries are compared with, or the number of a row or a column, as the model wrote it; empty where the selection needs neither.</param>
/// <param name="Number">The value as a number; null unless the selection compares numbers with it.</param>
/// <param name="Line">The number of the row or the column, from 1; null unless the selection asks for one.</param>
/// <param name="From">The entry to begin with, from 1, row by row.</param>
internal sealed record ReadResultRequest(StoredCalculationResult Result, ResultEntrySelection Selection, string Value, EDecimal? Number, int? Line, int From)
{
    /// <summary>
    /// The row to begin with, from 1. No entry before it makes a difference to the answer.
    /// </summary>
    /// <remarks>
    /// A selection which counts the entries that match, or could not be compared, counts those of the whole result.
    /// </remarks>
    public int FirstRow => this.Selection switch
    {
        ResultEntrySelection.ROW => this.Line!.Value,
        ResultEntrySelection.ALL or ResultEntrySelection.COLUMN => (this.From - 1) / this.Result.ColumnCount + 1,
        _ => 1,
    };
}