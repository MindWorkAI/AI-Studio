using System.Text.Json.Nodes;

using AIStudio.Tools.CalculationResults;
using AIStudio.Tools.Mathematics;
using AIStudio.Tools.Tables;

namespace AIStudio.Tools.ToolCallingSystem.ToolCallingImplementations.BusinessMathematics;

/// <summary>
/// A schedule as a table, for the model and for the user.
/// </summary>
/// <remarks>
/// The model reads the columns by the same names in every language, and the user in the language of the app.
/// </remarks>
/// <param name="ToolId">The ID of the tool which computed it.</param>
/// <param name="Operation">What the tool did, as the model names it.</param>
/// <param name="Keys">The names of the columns for the model.</param>
/// <param name="Columns">The columns for the user.</param>
/// <param name="Rows">The cells of each row.</param>
internal sealed record ScheduleTable(string ToolId, string Operation, IReadOnlyList<string> Keys, IReadOnlyList<TableColumn> Columns, IReadOnlyList<IReadOnlyList<string>> Rows)
{
    private const string NAME = "schedule";

    /// <summary>
    /// The format of a column which numbers the rows, or names a year: without decimals, and without a separator for thousands.
    /// </summary>
    public static readonly TableNumberFormat PLAIN_NUMBERS = TableNumberFormat.TryRead("0", out var format) ? format : throw new InvalidOperationException("Plain numbers have no format.");

    /// <summary>
    /// Creates the table.
    /// </summary>
    /// <param name="toolId">The ID of the tool which computed it.</param>
    /// <param name="operation">What the tool did, as the model names it.</param>
    /// <param name="columns">The columns.</param>
    /// <param name="rows">The rows.</param>
    /// <typeparam name="T">A row of the schedule.</typeparam>
    public static ScheduleTable Of<T>(string toolId, string operation, IReadOnlyList<ScheduleColumn<T>> columns, IEnumerable<T> rows) => new(
        toolId,
        operation,
        [..columns.Select(column => column.Key)],
        [..columns.Select(column => column.Column)],
        [..rows.Select(row => columns.Select(column => column.CellOf(row)).ToList())]);

    /// <summary>
    /// Writes a single row for the model, with the name of each column.
    /// </summary>
    /// <param name="index">The index of the row.</param>
    public JsonObject WriteRow(Index index) => new(this.Keys.Zip(this.Rows[index], (key, cell) => KeyValuePair.Create<string, JsonNode?>(key, cell)));

    /// <summary>
    /// Writes all rows for the model.
    /// </summary>
    public JsonObject WriteRows() => Write(this.Keys, this.Rows);

    /// <summary>
    /// Writes a table for the model: the names of the columns once, and the cells of each row in their order.
    /// </summary>
    /// <param name="keys">The names of the columns.</param>
    /// <param name="rows">The cells of each row.</param>
    public static JsonObject Write(IEnumerable<string> keys, IEnumerable<IEnumerable<string>> rows) => new()
    {
        ["columns"] = FinancialAnswer.Write(keys),
        ["rows"] = new JsonArray([..rows.Select(FinancialAnswer.Write)]),
    };

    /// <summary>
    /// The table as it is stored with the chat.
    /// </summary>
    /// <param name="toolCallId">The ID of the tool call.</param>
    /// <param name="verification">How far the values were checked.</param>
    public NewCalculationResult ToNewResult(string toolCallId, SymbolicVerification verification) => NewCalculationResult.OfTable(toolCallId, this.ToolId, this.Operation, NAME, this.Columns, this.Rows.Count, verification, this.Rows);
}