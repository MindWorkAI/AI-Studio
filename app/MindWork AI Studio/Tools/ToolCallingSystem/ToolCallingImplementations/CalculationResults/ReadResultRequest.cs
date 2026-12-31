using AIStudio.Tools.CalculationResults;

using PeterO.Numbers;

namespace AIStudio.Tools.ToolCallingSystem.ToolCallingImplementations.CalculationResults;

/// <summary>
/// What a call of read_result asks for.
/// </summary>
/// <param name="Result">The stored result.</param>
/// <param name="Selection">Which of its entries to return, or of a table, which of its rows.</param>
/// <param name="Value">What the entries are compared with, the number of a row, or the number or name of a column, as the model wrote it; empty where the selection needs none of them.</param>
/// <param name="Number">The value as a number; null unless the selection compares numbers with it.</param>
/// <param name="From">The entry to begin with, from 1, row by row; of a table, the row to begin with.</param>
internal sealed record ReadResultRequest(StoredCalculationResult Result, ResultEntrySelection Selection, string Value, EDecimal? Number, int From)
{
    /// <summary>
    /// The number of the row, from 1; null unless the selection asks for one.
    /// </summary>
    public int? Row { get; init; }

    /// <summary>
    /// The number of the column to return, or of the one of a table to search or to compare, from 1; null when there is none.
    /// </summary>
    /// <remarks>
    /// The number of a column which the model names stands in the file only, see ReadResultTool.FindColumn.
    /// </remarks>
    public int? Column { get; init; }

    /// <summary>
    /// The number or the name of the column of a table, as the model wrote it; null when it wrote none.
    /// </summary>
    public string? ColumnText { get; init; }

    /// <summary>
    /// Whether the result is a table, whose rows are returned as a whole.
    /// </summary>
    public bool IsTable => this.Result.Kind is CalculationResultKind.TABLE;

    /// <summary>
    /// Whether the selection compares numbers.
    /// </summary>
    public bool ComparesNumbers => this.Selection is ResultEntrySelection.GREATER_THAN or ResultEntrySelection.LESS_THAN or ResultEntrySelection.LARGEST or ResultEntrySelection.SMALLEST;

    /// <summary>
    /// How many entries the result has; of a table, how many rows.
    /// </summary>
    public long EntryCount => (long)this.Result.RowCount * this.EntriesPerRow;

    /// <summary>
    /// The row to begin with, from 1. No entry before it makes a difference to the answer.
    /// </summary>
    /// <remarks>
    /// A selection which counts the entries that match, or could not be compared, counts those of the whole result.
    /// </remarks>
    public int FirstRow => this.Selection switch
    {
        ResultEntrySelection.ROW => this.Row!.Value,
        ResultEntrySelection.ALL or ResultEntrySelection.COLUMN => (this.From - 1) / this.EntriesPerRow + 1,
        _ => 1,
    };

    private int EntriesPerRow => this.IsTable ? 1 : this.Result.ColumnCount;
}