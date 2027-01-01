using AIStudio.Tools.CalculationResults;
using AIStudio.Tools.PluginSystem;
using AIStudio.Tools.Tables;

using Microsoft.AspNetCore.Components;

namespace AIStudio.Components;

/// <summary>
/// Shows a stored result of a tool: how accurate it is, and its values, of which the user sees some rows and columns at a time.
/// </summary>
/// <remarks>
/// What the user sees here never reaches a model, so it did not pass the prompt injection filter.
/// </remarks>
public partial class StoredResultViewer : MSGComponentBase
{
    private const int COLUMNS_PER_PAGE = 10;

    /// <summary>
    /// How long a page may take before the user sees that it is on its way. Hardly any one takes longer.
    /// </summary>
    private static readonly TimeSpan TIME_WITHOUT_PROGRESS = TimeSpan.FromMilliseconds(300);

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

    /// <summary>
    /// Tells that the file of the result is there and can be read.
    /// </summary>
    [Parameter]
    public EventCallback OnOpened { get; set; }

    [Inject]
    private ILogger<StoredResultViewer> Logger { get; init; } = null!;

    /// <summary>
    /// Stops reading once the user closes the viewer.
    /// </summary>
    private readonly CancellationTokenSource closing = new();

    private CancellationToken closingToken;

    /// <summary>
    /// Stops reading a page once the user wants to see another one.
    /// </summary>
    private CancellationTokenSource? loading;

    private StoredResultPages? pages;

    /// <summary>
    /// The page the user sees.
    /// </summary>
    private StoredResultPage? page;

    private CalculationResultIssue? issue;

    /// <summary>
    /// The first row the user wants to see, whose page may still be on its way.
    /// </summary>
    private int wantedRow = 1;

    private int firstColumn = 1;

    private bool showsExactValues;

    private bool isLoading;

    #region Overrides of ComponentBase

    protected override async Task OnInitializedAsync()
    {
        // Taken before the first await: Blazor may dispose the component meanwhile, see "Loops of a component" in app/AGENTS.md:
        this.closingToken = this.closing.Token;
        await base.OnInitializedAsync();
        await this.OpenAsync();
    }

    #endregion

    #region Overrides of MSGComponentBase

    protected override async ValueTask DisposeResourcesAsync()
    {
        await this.closing.CancelAsync();
        if (this.pages is not null)
            await this.pages.DisposeAsync();

        this.loading?.Dispose();
        this.closing.Dispose();
        await base.DisposeResourcesAsync();
    }

    #endregion

    /// <summary>
    /// Whether the result has decimals as well as exact values, so that the user can choose.
    /// </summary>
    private bool HasBothForms => this.page?.Rows[0] is { Exact: not null, Decimals: not null };

    private IReadOnlyList<StoredResultColumn> ShownColumns
    {
        get
        {
            var header = this.pages!.Header;
            var numbers = Enumerable.Range(this.firstColumn, Math.Min(COLUMNS_PER_PAGE, header.ColumnCount - this.firstColumn + 1));
            if (header.Kind is not CalculationResultKind.TABLE)
                return [..numbers.Select(number => new StoredResultColumn(number, header.Kind is CalculationResultKind.VECTOR ? T("Value") : StoredResultTextsForUser.Count(number), TableColumnType.NUMBER))];

            var columns = header.TableColumns;
            return [..numbers.Select(number => new StoredResultColumn(number, StoredResultTextsForUser.OfColumnName(columns[number - 1].Name), columns[number - 1].Type, columns[number - 1].Format))];
        }
    }

    private string TextOf(CalculationResultRow row, StoredResultColumn column)
    {
        var index = column.Number - 1;
        if (row.Cells is { } cells)
            return StoredResultTextsForUser.OfCell(column.Type, column.Format, cells[index], I18N.I.Culture);

        return StoredResultTextsForUser.OfValue(this.showsExactValues && row.Exact is { } exact ? exact[index] : row.DecimalOrExactAt(index), I18N.I.Culture);
    }

    private async Task OpenAsync()
    {
        try
        {
            var openedPages = new StoredResultPages(await Task.Run(() => this.Store.OpenAsync(this.Result, this.closingToken), this.closingToken));
            if (this.closingToken.IsCancellationRequested)
            {
                await openedPages.DisposeAsync();
                return;
            }

            this.pages = openedPages;
        }
        catch (OperationCanceledException) when (this.closingToken.IsCancellationRequested)
        {
            // The user closed the viewer.
            return;
        }
        catch (CalculationResultException exception)
        {
            this.ShowIssue(exception);
            return;
        }

        await this.ShowRowsAsync(1);
        if (this.page is not null)
            await this.OnOpened.InvokeAsync();
    }

    /// <remarks>
    /// Finding a row in a large file means reading everything before it, so this runs beside the thread which renders the window.
    /// </remarks>
    private async Task ShowRowsAsync(int firstRow)
    {
        if (this.pages is not { } openPages || this.closingToken.IsCancellationRequested)
            return;

        if (this.loading is not null)
        {
            await this.loading.CancelAsync();
            this.loading.Dispose();
        }

        var currentLoading = CancellationTokenSource.CreateLinkedTokenSource(this.closingToken);
        var token = currentLoading.Token;
        this.loading = currentLoading;
        this.wantedRow = firstRow;
        try
        {
            var read = Task.Run(() => openPages.ReadAsync(firstRow, token), token);
            if (await Task.WhenAny(read, Task.Delay(TIME_WITHOUT_PROGRESS, token)) != read && !token.IsCancellationRequested)
            {
                this.isLoading = true;
                this.StateHasChanged();
            }

            this.page = await read;
            this.isLoading = false;
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested)
        {
            // The user closed the viewer or wants to see another page, whose own call goes on from here.
        }
        catch (CalculationResultException exception)
        {
            this.ShowIssue(exception);
        }
    }

    private void ShowIssue(CalculationResultException exception)
    {
        this.Logger.LogWarning(exception, "Could not show a stored result: {Issue}.", exception.Issue);
        this.issue = exception.Issue;
    }
}