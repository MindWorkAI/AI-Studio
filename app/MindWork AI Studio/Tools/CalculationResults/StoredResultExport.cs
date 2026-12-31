using AIStudio.Tools.OpenXml;
using AIStudio.Tools.PluginSystem;
using AIStudio.Tools.Services;
using AIStudio.Tools.Tables;

namespace AIStudio.Tools.CalculationResults;

/// <summary>
/// Exports a stored result as a file for a spreadsheet, which the user saves.
/// </summary>
/// <remarks>
/// After the save dialog, the export runs apart from the window, so that the user may close the result and go on elsewhere
/// meanwhile; its notification lets the user cancel it.<br/><br/>
///
/// The file carries no notice that AI generated it: AI Studio computed the values, not a model.
/// </remarks>
internal static class StoredResultExport
{
    private const string DEFAULT_NAME_OF_DECIMALS = "Decimal numbers";

    private const string DEFAULT_NAME_OF_EXACT_VALUES = "Exact values";

    /// <summary>
    /// How many characters of a CSV file come together before they go into the file.
    /// </summary>
    private const int BLOCK_CHARACTERS = 65_536;

    private const int FILE_BUFFER_SIZE = 131_072;

    /// <summary>
    /// How many rows tell how wide the columns of an Excel file have to be. The rows of a large result take a while to read.
    /// </summary>
    private const int MEASURED_ROWS = 1_000;

    private static readonly ILogger LOGGER = Program.LOGGER_FACTORY.CreateLogger(nameof(StoredResultExport));

    private static string TB(string fallbackEN) => I18N.I.T(fallbackEN, typeof(StoredResultExport).Namespace, nameof(StoredResultExport));

    private static string TA(string fallbackEN) => I18N.I.TA(fallbackEN, typeof(StoredResultExport).Namespace, nameof(StoredResultExport));

    /// <summary>
    /// Why a result cannot go into an Excel file, for the user.
    /// </summary>
    public static string TooLargeForWorkbookText => TB("This result has more rows or columns than an Excel file can hold.");

    /// <summary>
    /// Whether an Excel file has room for a result, as far as its reference tells.
    /// </summary>
    /// <remarks>
    /// Complex numbers take two columns each, which shows only in the file of the result, see StoredResultContent.
    /// </remarks>
    /// <param name="result">The reference of the result.</param>
    public static bool FitsIntoWorkbook(StoredCalculationResult result) => WorkbookCells.HasRoomFor(result.RowCount, result.ColumnCount);

    /// <summary>
    /// Lets the user choose a file and writes the result into it.
    /// </summary>
    /// <param name="rustService">The Rust service, used for the save dialog.</param>
    /// <param name="store">The results of the chat.</param>
    /// <param name="result">The reference of the result.</param>
    /// <param name="format">The format to write, MICROSOFT_EXCEL or CSV.</param>
    /// <param name="ietfTag">The IETF tag of the language whose spreadsheets shall read a CSV file, see CsvWriter.SeparatorFor.</param>
    public static async Task ExportAsync(RustService rustService, CalculationResultStore store, StoredCalculationResult result, FileExportFormat format, string ietfTag)
    {
        if (format is not (FileExportFormat.MICROSOFT_EXCEL or FileExportFormat.CSV) || format.FileTypeFilter is not { } fileTypeFilter)
            throw new ArgumentOutOfRangeException(nameof(format), format, "A stored result cannot be exported in this format.");

        var response = await rustService.SaveFile(TB("Export stored result"), [fileTypeFilter], format.ToSuggestedFileName($"{result.Name} {result.Id}"));
        if (response.UserCancelled)
        {
            LOGGER.LogInformation("User cancelled the save dialog.");
            return;
        }

        LOGGER.LogInformation("The user chose the path '{SaveFilePath}' for the {ExportFormat} export of a stored result.", response.SaveFilePath, format);
        using var progress = new FileExportProgress(canCancel: true);
        await using var feedback = new FileExportFeedback();
        feedback.ShowRunning(response.SaveFilePath, progress);
        var token = progress.Token;
        try
        {
            if (await Task.Run(() => WriteAsync(store, result, format, response.SaveFilePath, ietfTag, token), token))
                await feedback.SucceededAsync(AppIcons.SUCCESS, TB("The export succeeded."), response.SaveFilePath, true);
            else
                await MessageBus.INSTANCE.SendError(new(AppIcons.ERROR, TooLargeForWorkbookText));
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested)
        {
            // The user knows, and the target holds nothing of the export:
            LOGGER.LogInformation("The user cancelled the export of a stored result.");
        }
        catch (CalculationResultException exception)
        {
            LOGGER.LogWarning(exception, "Could not export a stored result: {Issue}.", exception.Issue);
            await MessageBus.INSTANCE.SendError(new(AppIcons.ERROR, exception.Issue.Message));
        }
        catch (Exception exception)
        {
            LOGGER.LogError(exception, "Error during the {ExportFormat} export of a stored result.", format);
            await MessageBus.INSTANCE.SendError(new(AppIcons.ERROR, TA("The export failed. Please check that the file is not open in another program and that there is enough free space on the disk.")));
        }
    }

    /// <summary>
    /// Writes a result into a file.
    /// </summary>
    /// <remarks>
    /// The complete file comes about in the temporary folder of AI Studio first, see StagedDocument. It waits for the disk
    /// while it does so: never call it on the thread which renders the window.
    /// </remarks>
    /// <param name="store">The results of the chat.</param>
    /// <param name="result">The reference of the result.</param>
    /// <param name="format">The format to write, MICROSOFT_EXCEL or CSV.</param>
    /// <param name="targetPath">The path of the file, which may exist.</param>
    /// <param name="ietfTag">The IETF tag of the language whose spreadsheets shall read a CSV file.</param>
    /// <param name="token">The cancellation token.</param>
    /// <returns>False when an Excel file has no room for the result; nothing was written then.</returns>
    /// <exception cref="CalculationResultException">The file of the result is missing, or it does not hold what AI Studio wrote.</exception>
    internal static async Task<bool> WriteAsync(CalculationResultStore store, StoredCalculationResult result, FileExportFormat format, string targetPath, string ietfTag, CancellationToken token)
    {
        var content = await StoredResultContent.InspectAsync(store, result, token);
        if (format is FileExportFormat.MICROSOFT_EXCEL && !content.FitsIntoWorkbook)
            return false;

        using var stagedFile = StagedDocument.Create(format.FileExtension, LOGGER);
        await using (var stream = new FileStream(stagedFile.FilePath, FileMode.CreateNew, FileAccess.Write, FileShare.None, FILE_BUFFER_SIZE))
        {
            if (format is FileExportFormat.MICROSOFT_EXCEL)
                WorkbookWriter.Write(stream, SheetsOf(content, targetPath), string.Empty, DateTime.UtcNow, token);
            else
            {
                await using var writer = new StreamWriter(stream, format.FileEncoding);
                TableTextFormat.ForNewFile(isTabSeparated: false, ietfTag).WriteFile(writer, new StoredResultRows(content, isExact: false, forWorkbook: false), BLOCK_CHARACTERS, token);
            }
        }

        await stagedFile.WriteIntoAsync(targetPath, token);
        return true;
    }

    /// <summary>
    /// The sheets of an Excel file: the decimals, which a spreadsheet computes with, and the exact values, when there are both.
    /// </summary>
    private static IReadOnlyList<WorkbookSheet> SheetsOf(StoredResultContent content, string targetPath)
    {
        var decimals = new StoredResultRows(content, isExact: false, forWorkbook: true);
        if (!content.HasBothForms)
            return [new(WorkbookSheetName.OfFile(targetPath), decimals) { MeasuredRowCount = MEASURED_ROWS }];

        var nameOfDecimals = TB("Decimal numbers");
        var nameOfExactValues = TB("Exact values");
        if (!WorkbookSheetName.IsValid(nameOfDecimals) || !WorkbookSheetName.IsValid(nameOfExactValues) || nameOfDecimals.Equals(nameOfExactValues, StringComparison.OrdinalIgnoreCase))
        {
            nameOfDecimals = DEFAULT_NAME_OF_DECIMALS;
            nameOfExactValues = DEFAULT_NAME_OF_EXACT_VALUES;
        }

        return
        [
            new(nameOfDecimals, decimals) { MeasuredRowCount = MEASURED_ROWS },
            new(nameOfExactValues, new StoredResultRows(content, isExact: true, forWorkbook: true)) { MeasuredRowCount = MEASURED_ROWS },
        ];
    }
}