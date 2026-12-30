using AIStudio.Components;
using AIStudio.Tools.CalculationResults;
using AIStudio.Tools.Services;
using AIStudio.Tools.Tables;

using Microsoft.AspNetCore.Components;

namespace AIStudio.Dialogs;

/// <summary>
/// Shows a stored result of a tool, of which the AI received a summary only.
/// </summary>
/// <remarks>
/// Only the table scrolls: the dialog fits the window, see dialog-content-fit in app.css.
/// </remarks>
public partial class StoredResultDialog : MSGComponentBase
{
    [CascadingParameter]
    private IMudDialogInstance MudDialog { get; set; } = null!;

    /// <summary>
    /// The reference of the result.
    /// </summary>
    [Parameter, EditorRequired]
    public StoredCalculationResult Result { get; set; } = null!;

    /// <summary>
    /// The results of its chat.
    /// </summary>
    [Parameter, EditorRequired]
    public CalculationResultStore Store { get; set; } = null!;

    [Inject]
    private RustService RustService { get; init; } = null!;

    /// <summary>
    /// Whether the file of the result is there and can be read, so that an export makes sense.
    /// </summary>
    private bool canExport;

    /// <summary>
    /// Why the result cannot go into an Excel file; null when it can.
    /// </summary>
    private string? WhyNoWorkbook => WorkbookCells.HasRoomFor(this.Result.RowCount, this.Result.ColumnCount) ? null : StoredResultExport.TooLargeForWorkbookText;

    private async Task ExportAsync(FileExportFormat format)
    {
        // Which characters separate columns and decimals depends on the language, see CsvWriter.SeparatorFor:
        var language = await this.SettingsManager.GetActiveLanguagePlugin();
        await StoredResultExport.ExportAsync(this.RustService, this.Store, this.Result, format, language.IETFTag);
    }

    private void Close() => this.MudDialog.Cancel();

    /// <summary>
    /// Shows a stored result.
    /// </summary>
    /// <param name="dialogService">The dialog service.</param>
    /// <param name="result">The reference of the result.</param>
    /// <param name="store">The results of its chat.</param>
    public static async Task OpenDialogAsync(IDialogService dialogService, StoredCalculationResult result, CalculationResultStore store)
    {
        var dialogParameters = new DialogParameters<StoredResultDialog>
        {
            { x => x.Result, result },
            { x => x.Store, store },
        };

        var dialogReference = await dialogService.ShowAsync<StoredResultDialog>(result.Description, dialogParameters, DialogOptions.FULLSCREEN_WIDE);
        await dialogReference.Result;
    }
}