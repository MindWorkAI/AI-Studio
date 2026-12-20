using AIStudio.Components;
using AIStudio.Settings;
using AIStudio.Tools.Services;
using AIStudio.Tools.Services.Indexing;

using Microsoft.AspNetCore.Components;

namespace AIStudio.Dialogs;

/// <summary>
/// Compares the stored indexes of data sources with an embedding provider, while the user waits to save an edit.
/// </summary>
/// <remarks>
/// Starts on its own and closes on its own, with a verdict for every data source it was given, cf.
/// DataSourceReindexWarning. The user may skip the comparison: every data source not compared by then
/// counts as UNAVAILABLE, so the question names it as not compared, and the next run compares it.
/// </remarks>
public partial class EmbeddingComparisonDialog : MSGComponentBase
{
    [CascadingParameter]
    private IMudDialogInstance MudDialog { get; set; } = null!;

    [Inject]
    private DataSourceEmbeddingService DataSourceEmbeddingService { get; init; } = null!;

    /// <summary>
    /// The data sources to compare, as they would be stored, cf. DataSourceEmbeddingService.GetComparableDataSourcesAsync.
    /// </summary>
    [Parameter]
    public IReadOnlyList<IIndexedDataSource> DataSources { get; set; } = [];

    /// <summary>
    /// The embedding provider the data sources would use.
    /// </summary>
    [Parameter]
    public EmbeddingProvider EmbeddingProvider { get; set; } = EmbeddingProvider.NONE;

    /// <summary>
    /// The API key the user is entering, or null for the stored one.
    /// </summary>
    [Parameter]
    public string? APIKeyProvisional { get; set; }

    private readonly CancellationTokenSource cancellationTokenSource = new();

    private string currentName = string.Empty;
    private int currentNumber;
    private bool isSkipping;

    #region Overrides of ComponentBase

    protected override async Task OnAfterRenderAsync(bool firstRender)
    {
        await base.OnAfterRenderAsync(firstRender);
        if (firstRender)
            await this.CompareAsync();
    }

    #endregion

    private string ProgressMessage => this.currentNumber is 0
        ? T("Preparing the comparison...")
        : string.Format(T("Comparing '{0}' ({1} of {2})..."), this.currentName, this.currentNumber, this.DataSources.Count);

    private async Task CompareAsync()
    {
        // Taken before the first await, cf. "Loops of a component" in app/AGENTS.md:
        var token = this.cancellationTokenSource.Token;

        // Every data source not compared by the end counts as not compared:
        var verdicts = this.DataSources.ToDictionary(dataSource => dataSource.Id, _ => EmbeddingEquivalenceVerdict.UNAVAILABLE, StringComparer.OrdinalIgnoreCase);
        foreach (var dataSource in this.DataSources)
        {
            if (token.IsCancellationRequested)
                break;

            this.currentName = dataSource.Name;
            this.currentNumber++;
            await this.InvokeAsync(this.StateHasChanged);

            try
            {
                verdicts[dataSource.Id] = await this.DataSourceEmbeddingService.CompareWithStoredIndexAsync(dataSource, this.EmbeddingProvider, this.APIKeyProvisional, token);
            }
            catch (OperationCanceledException) when (token.IsCancellationRequested)
            {
                break;
            }
        }

        this.MudDialog.Close(DialogResult.Ok<IReadOnlyDictionary<string, EmbeddingEquivalenceVerdict>>(verdicts));
    }

    private void Skip()
    {
        this.isSkipping = true;
        this.cancellationTokenSource.Cancel();
    }

    #region Overrides of MSGComponentBase

    protected override void DisposeResources()
    {
        this.cancellationTokenSource.Cancel();
        this.cancellationTokenSource.Dispose();
        base.DisposeResources();
    }

    #endregion
}