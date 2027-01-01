using System.Globalization;
using System.Text.Json.Nodes;

using AIStudio.Tools.CalculationResults;
using AIStudio.Tools.Mathematics;

namespace AIStudio.Tools.ToolCallingSystem.ToolCallingImplementations.BusinessMathematics;

/// <summary>
/// What a tool which computes a schedule tells the model. The user gets the whole table below the answer.
/// </summary>
/// <remarks>
/// A model which has to copy hundreds of rows into its answer drops some of them or changes a number. So the table is
/// stored with the chat, and the model reads what it needs to talk about it. An assistant stores nothing, and there, the
/// model gets the rows of a short schedule.
/// </remarks>
/// <param name="Summary">What the model learns besides the rows, such as the sums.</param>
/// <param name="Table">The table.</param>
/// <param name="Verification">How far the schedule was checked.</param>
/// <param name="Issues">What the model has to mention.</param>
internal sealed record ScheduleAnswer(JsonObject Summary, ScheduleTable Table, SymbolicVerification Verification, IReadOnlyList<string> Issues)
{
    /// <summary>
    /// How many rows the model reads next to a stored table, such as two years of monthly payments.
    /// </summary>
    public const int MAX_ROWS_NEXT_TO_TABLE = 24;

    /// <summary>
    /// How many rows the model reads when nothing is stored, such as five years of monthly payments.
    /// </summary>
    public const int MAX_ROWS_WITHOUT_TABLE = 60;

    /// <summary>
    /// Stores the table where the chat keeps results, and writes the answer.
    /// </summary>
    /// <param name="context">The context of the tool call.</param>
    /// <param name="token">The cancellation token.</param>
    /// <returns>The result of the tool call.</returns>
    public async Task<ToolExecutionResult> FinishAsync(ToolExecutionContext context, CancellationToken token)
    {
        if (context.CalculationResults is not { } store)
            return new() { JsonContent = this.ToJson(null) };

        if (this.Verification is SymbolicVerification.FAILED)
            return new() { JsonContent = this.ToJson(null, "The table was not stored, since it failed its check, so no ID names it.") };

        var receipt = await store.StoreAsync(this.Table.ToNewResult(context.ToolCallId, this.Verification), token);
        return receipt.Result is { } stored
            ? new() { JsonContent = this.ToJson(stored), StoredResults = [stored] }
            : new() { JsonContent = this.ToJson(null, $"The table was not stored, so no ID names it. {receipt.Reason.DescriptionForModel}") };
    }

    private JsonObject ToJson(StoredCalculationResult? stored, params ReadOnlySpan<string> furtherIssues)
    {
        var json = this.Summary.DeepClone().AsObject();
        List<string> allIssues = [..this.Issues, ..furtherIssues];
        if (stored is not null)
            json["stored_result"] = stored.Id;

        var maximum = stored is null ? MAX_ROWS_WITHOUT_TABLE : MAX_ROWS_NEXT_TO_TABLE;
        if (this.Table.Rows.Count <= maximum)
            json["schedule"] = this.Table.WriteRows();
        else
        {
            json["first_row"] = this.Table.WriteRow(0);
            json["last_row"] = this.Table.WriteRow(^1);
            if (stored is null)
                allIssues.Add(string.Create(CultureInfo.InvariantCulture, $"The schedule has {this.Table.Rows.Count} rows, and without a stored table, the tool returns at most {MAX_ROWS_WITHOUT_TABLE}. So only the first and the last one are here."));
        }

        json["verification"] = this.Verification.ResultName;
        if (allIssues.Count > 0)
            json["issues"] = FinancialAnswer.Write(allIssues);

        return json;
    }
}