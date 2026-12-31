using AIStudio.Tools.CalculationResults;
using AIStudio.Tools.Services;

using Microsoft.AspNetCore.Components;

namespace AIStudio.Components;

/// <summary>
/// The entries of a menu which export a stored result as an Excel or CSV file, for every menu which offers this.
/// </summary>
public partial class StoredResultExportItems : MSGComponentBase
{
    /// <summary>
    /// The reference of the result.
    /// </summary>
    [Parameter, EditorRequired]
    public StoredCalculationResult Result { get; set; } = null!;

    /// <summary>
    /// Gives the results of the chat, or null when there is no chat anymore.
    /// </summary>
    [Parameter, EditorRequired]
    public Func<CalculationResultStore?> StoreFunc { get; set; } = static () => null;

    [Inject]
    private RustService RustService { get; init; } = null!;

    /// <summary>
    /// The formats which can hold the result.
    /// </summary>
    private IReadOnlyList<FileExportFormat> Formats => StoredResultExport.FitsIntoWorkbook(this.Result) ? [FileExportFormat.MICROSOFT_EXCEL, FileExportFormat.CSV] : [FileExportFormat.CSV];

    private async Task ExportAsync(FileExportFormat format)
    {
        if (this.StoreFunc() is not { } store)
            return;

        // Which characters separate columns and decimals depends on the language, see CsvWriter.SeparatorFor:
        var language = await this.SettingsManager.GetActiveLanguagePlugin();
        await StoredResultExport.ExportAsync(this.RustService, store, this.Result, format, language.IETFTag);
    }
}