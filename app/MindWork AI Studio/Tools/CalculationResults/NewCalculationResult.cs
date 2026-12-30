using AIStudio.Tools.Mathematics;

namespace AIStudio.Tools.CalculationResults;

/// <summary>
/// A calculation result which a tool wants to store, see CalculationResultStore.StoreAsync.
/// </summary>
/// <param name="ToolCallId">The ID of the tool call which computed the result.</param>
/// <param name="ToolId">The ID of the tool.</param>
/// <param name="Operation">The operation of the tool, as the model names it.</param>
/// <param name="Name">What the result is to the call, which may store several results, e.g., the factors of a matrix.</param>
/// <param name="Kind">What the result is.</param>
/// <param name="RowCount">How many rows it has, for a vector how many entries.</param>
/// <param name="ColumnCount">How many columns it has, for a vector 1.</param>
/// <param name="Digits">How many significant digits every decimal has for certain; null for a result without decimals.</param>
/// <param name="Condition">Where the result holds, in the syntax of the Mathematics tools; null when it holds everywhere, or when nothing is known about it.</param>
/// <param name="Verification">How far the result was checked, those it was computed from included. One which failed its check is never stored.</param>
/// <param name="Rows">The rows. Each is written before the next one is asked for.</param>
public sealed record NewCalculationResult(string ToolCallId, string ToolId, string Operation, string Name, CalculationResultKind Kind, int RowCount, int ColumnCount, int? Digits, string? Condition, SymbolicVerification Verification, IEnumerable<CalculationResultRow> Rows)
{
    /// <summary>
    /// By how much each decimal may be off at most, for a result which was only computed numerically, see CalculationResultHeader.Error.
    /// </summary>
    public double? Error { get; init; }
}