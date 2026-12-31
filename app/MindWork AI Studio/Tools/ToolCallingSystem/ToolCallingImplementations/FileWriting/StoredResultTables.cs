using System.Globalization;
using System.Text.Json.Nodes;

using AIStudio.Tools.CalculationResults;
using AIStudio.Tools.FileWriting;
using AIStudio.Tools.PluginSystem;
using AIStudio.Tools.Tables;

namespace AIStudio.Tools.ToolCallingSystem.ToolCallingImplementations.FileWriting;

/// <summary>
/// Writes a stored calculation result into a new file, in place of a table the model passes.
/// </summary>
/// <remarks>
/// The file holds the same as one which the user exports, see StoredResultWriter. It carries no notice that AI generated it
/// either, since AI Studio computed the values. The model names the result by its ID and never sees its values here: it
/// learns the size of the table and the names of the sheets, which come from AI Studio, but not the names of the columns,
/// which may come from a chat somebody imported.
/// </remarks>
internal static class StoredResultTables
{
    private static string TB(string fallbackEN) => I18N.I.T(fallbackEN, typeof(StoredResultTables).Namespace, nameof(StoredResultTables));

    /// <summary>
    /// The argument with the ID of the result.
    /// </summary>
    public const string STORED_RESULT_ARGUMENT = "stored_result";

    /// <summary>
    /// Finds out how the result of a call goes into its file.
    /// </summary>
    /// <remarks>
    /// Reads only the beginning of the result, so that the user does not wait for the confirmation. Whether complex numbers
    /// make it too wide for an Excel file shows only later, see SaveAsync.
    /// </remarks>
    /// <param name="request">The call, which names a result.</param>
    /// <param name="target">The file, see CreateTableTool.ResolveTarget.</param>
    /// <param name="access">Where the tools may write.</param>
    /// <param name="store">The results of the conversation, or null when it has none.</param>
    /// <param name="token">The cancellation token of the call.</param>
    /// <exception cref="ToolExecutionBlockedException">The file may not be written.</exception>
    /// <exception cref="ArgumentException">There is no such result, its file cannot be used, or an Excel file has no room for it.</exception>
    public static async Task<StoredResultTablePlan> PlanAsync(CreateTableRequest request, FileWriteTarget target, FileWritingAccess access, CalculationResultStore? store, CancellationToken token)
    {
        var filePlan = access.Plan(target, request.Mode, bytes: null);
        var id = request.StoredResultId ?? string.Empty;
        if (!CalculationResultId.TryGetNumber(id, out _))
            throw new ArgumentException($"Argument '{STORED_RESULT_ARGUMENT}' must be the ID of a stored result, such as r1, but was '{TableCellReport.Echo(id)}'. {StoredResultArguments.DescribeResults(store)}");

        var result = StoredResultArguments.Find(id, $"Argument '{STORED_RESULT_ARGUMENT}'", store);
        var format = TableFileFormat.OfPath(request.Path);
        if (format is TableFileFormat.XLSX && !WorkbookCells.HasRoomFor(result.RowCount, result.ColumnCount))
            throw RefuseSize(result, result.ColumnCount);

        await using var reader = await StoredResultArguments.OpenAsync(result, store!, token);
        return new(filePlan, format, result, store!);
    }

    /// <summary>
    /// Says what the file is going to hold, for the user who confirms the call.
    /// </summary>
    /// <param name="plan">How the result goes into its file.</param>
    public static IEnumerable<ToolCallSentence> Describe(StoredResultTablePlan plan)
    {
        yield return new(TB("The file will hold the stored result '{0}'."), [ToolCallValue.Of(plan.Result.Id)]);
        yield return new(TB("The number of rows of this result is {0}, and the number of its columns is {1}."), [ToolCallValue.Of(plan.Result.RowCount), ToolCallValue.Of(plan.Result.ColumnCount)]);
    }

    /// <summary>
    /// Writes the file.
    /// </summary>
    /// <param name="plan">How the result goes into its file.</param>
    /// <param name="mode">What to do when the file exists.</param>
    /// <param name="access">Where the tools may write.</param>
    /// <param name="ietfTag">The IETF tag of the language whose spreadsheets shall read a CSV file.</param>
    /// <param name="context">The call.</param>
    /// <param name="logger">Where the errors of the system go.</param>
    /// <param name="token">The cancellation token of the call.</param>
    /// <exception cref="ToolExecutionBlockedException">The file was not written.</exception>
    /// <exception cref="ArgumentException">The file of the result cannot be used, or an Excel file has no room for it.</exception>
    public static async Task<ToolExecutionResult> SaveAsync(StoredResultTablePlan plan, FileWriteMode mode, FileWritingAccess access, string ietfTag, ToolExecutionContext context, ILogger logger, CancellationToken token)
    {
        var target = plan.FilePlan.Target;
        try
        {
            var content = await StoredResultContent.InspectAsync(plan.Store, plan.Result, token);
            Action<Stream> write;
            JsonObject details;
            if (plan.Format is TableFileFormat.XLSX)
            {
                if (!content.FitsIntoWorkbook)
                    throw RefuseSize(plan.Result, content.DecimalColumnCount);

                var sheets = StoredResultWriter.SheetsOf(content, target.FullPath);
                write = stream => StoredResultWriter.WriteWorkbook(stream, sheets, token);
                details = new() { ["sheets"] = new JsonArray([..sheets.Select(sheet => JsonValue.Create(sheet.Name))]) };
            }
            else
            {
                var format = TableTextFormat.ForNewFile(plan.Format is TableFileFormat.TSV, ietfTag);
                write = stream => StoredResultWriter.WriteText(stream, content, format, TextFileFormat.Of(target).Encoding, token);
                details = TextTables.DescribeFormat(format);
                if (content.HasBothForms)
                    details["exact_values_not_in_file"] = true;
            }

            var outcome = await StagedTables.WriteAsync(write, mode, target, access, context.ConfirmedRequirement, logger, token);
            logger.LogInformation("Saved a stored result for the AI. ToolCallId={ToolCallId}, Format={Format}, Action={Action}, RowCount={RowCount}, ColumnCount={ColumnCount}, Bytes={Bytes}", context.ToolCallId, plan.Format, outcome.Plan.Action, content.Header.RowCount, content.DecimalColumnCount, outcome.File.SizeBytes);

            var result = FileWritingToolCalls.DescribeResult(outcome);
            result[STORED_RESULT_ARGUMENT] = plan.Result.Id;
            result["rows"] = content.Header.RowCount;
            result["columns"] = content.DecimalColumnCount;
            foreach (var (name, value) in details)
                result[name] = value?.DeepClone();

            return new()
            {
                JsonContent = result,
                WrittenFiles = [outcome.File],
                KnownFileContents = outcome.KnownContents,
            };
        }
        catch (CalculationResultException exception)
        {
            // The file of the result may have gone or changed since the call was planned:
            throw StoredResultArguments.Refuse(plan.Result, plan.Store, exception);
        }
    }

    private static ArgumentException RefuseSize(StoredCalculationResult result, long columnCount) =>
        new(string.Create(CultureInfo.InvariantCulture, $"The stored result {result.DescriptionForModel} takes {result.RowCount} rows and {columnCount} columns, but an Excel file holds at most {WorkbookCells.MAX_ROWS - 1} rows below the header and {WorkbookCells.MAX_COLUMNS} columns. A CSV or TSV file has no such limit."));
}