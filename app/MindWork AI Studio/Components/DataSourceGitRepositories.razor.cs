using AIStudio.Dialogs;
using AIStudio.Tools.Services;

using Microsoft.AspNetCore.Components;

using DialogOptions = AIStudio.Dialogs.DialogOptions;

namespace AIStudio.Components;

/// <summary>
/// Lists the Git repositories of a folder data source and what the index does with each, and lets
/// the user index the branch checked out in a repository the index keeps as it is.
/// </summary>
/// <remarks>
/// Listed whenever the folder holds a repository, so the user sees which branch the index holds before
/// anything goes differently than expected. A repository is kept while another branch is checked out
/// than the index holds, or while Git is at work in it, cf. GitBranchBinding. Its files stay searchable
/// as the index holds them. Indexing the branch checked out instead removes the files missing there and
/// prepares the new ones, which costs money with a cloud embedding provider, so the user is asked first.
/// <br /><br />
/// A data source which does not keep its repositories on their branch removes and prepares the files
/// with every switch. Its repositories are listed with the branch checked out only, together with the
/// advice to switch the binding on. Whether the data source keeps them comes from the states the last run
/// recorded, not from its settings, so the columns always fit the rows.
/// </remarks>
public partial class DataSourceGitRepositories : MSGComponentBase
{
    /// <summary>
    /// From this number of rows on, the table scrolls within a fixed height, e.g. for a folder with all
    /// the repositories somebody works on.
    /// </summary>
    private const int MAX_ROWS_WITHOUT_SCROLLING = 10;

    private const string SCROLLING_HEIGHT = "32em";

    private IReadOnlyList<DataSourceGitRepository> sortedRepositories = [];

    private bool keepsBranches;

    [Inject]
    private DataSourceEmbeddingService DataSourceEmbeddingService { get; init; } = null!;

    [Inject]
    private IDialogService DialogService { get; init; } = null!;

    /// <summary>
    /// The id of the data source.
    /// </summary>
    [Parameter]
    public string DataSourceId { get; set; } = string.Empty;

    /// <summary>
    /// The Git repositories of the data source, as its status names them.
    /// </summary>
    [Parameter]
    public IReadOnlyList<DataSourceGitRepository> Repositories { get; set; } = [];

    /// <summary>
    /// Called once the user chose to index the branch checked out in a repository, so that the page shows the run.
    /// </summary>
    [Parameter]
    public EventCallback BranchChosen { get; set; }

    /// <summary>
    /// Whether the user may edit the data source, which the organization may manage instead.
    /// </summary>
    [Parameter]
    public bool CanEditDataSource { get; set; }

    /// <summary>
    /// Called when the user wants to edit the data source, e.g. to keep its repositories on their branch.
    /// </summary>
    [Parameter]
    public EventCallback EditDataSourceRequested { get; set; }

    /// <inheritdoc />
    protected override void OnParametersSet()
    {
        // The repositories which need a look come first:
        this.sortedRepositories = this.Repositories
            .OrderByDescending(repository => repository.State.IsKept)
            .ThenBy(GetName, StringComparer.CurrentCultureIgnoreCase)
            .ThenBy(repository => repository.WorkTreePath, StringComparer.Ordinal)
            .ToList();

        this.keepsBranches = this.Repositories.Any(repository => repository.State is not DataSourceGitRepositoryState.FOLLOWS_CHECKOUT);
        base.OnParametersSet();
    }

    private string? TableHeight => this.sortedRepositories.Count > MAX_ROWS_WITHOUT_SCROLLING ? SCROLLING_HEIGHT : null;

    private static string GetName(DataSourceGitRepository repository) => Path.GetFileName(Path.TrimEndingDirectorySeparator(repository.WorkTreePath));

    private string GetCheckedOutText(DataSourceGitRepository repository) => repository switch
    {
        { State: DataSourceGitRepositoryState.KEPT_GIT_AT_WORK } => T("Git is at work"),
        { CheckedOutBranch: { } branch } => branch,
        _ => T("No branch (detached HEAD)"),
    };

    private string GetIndexedText(DataSourceGitRepository repository) => repository.IndexedBranch ?? T("None yet");

    /// <remarks>
    /// Only a data source which keeps its repositories on their branch shows the state, so a
    /// repository which follows the branch checked out needs no text.
    /// </remarks>
    private string GetStateText(DataSourceGitRepository repository) => repository.State switch
    {
        DataSourceGitRepositoryState.ON_INDEXED_BRANCH => T("Up to date"),
        DataSourceGitRepositoryState.NOT_BOUND_YET => T("Not bound to a branch yet"),
        DataSourceGitRepositoryState.KEPT_OTHER_BRANCH => T("Kept as indexed"),
        DataSourceGitRepositoryState.KEPT_GIT_AT_WORK => T("Kept while Git is at work"),
        _ => string.Empty,
    };

    private static Color GetStateColor(DataSourceGitRepository repository) => repository.State.IsKept ? Color.Warning : Color.Default;

    /// <remarks>
    /// Not while Git is at work: the repository comes back by itself once Git is done. Nor without a
    /// branch checked out, since there would be no branch to keep the repository on afterward.
    /// </remarks>
    private static bool CanIndexCheckedOutBranch(DataSourceGitRepository repository) => repository is { State: DataSourceGitRepositoryState.KEPT_OTHER_BRANCH, CheckedOutBranch: not null, IndexedBranch: not null };

    private async Task IndexCheckedOutBranch(DataSourceGitRepository repository)
    {
        var dialogParameters = new DialogParameters<ConfirmDialog>
        {
            {
                x => x.Message, string.Format(
                    TA("Do you want the index to hold the branch '{0}' of the Git repository '{1}' instead of '{2}'? AI Studio removes the files missing on '{0}' from the index and prepares the new and changed ones. With a cloud embedding provider, this costs money. Should you check out '{2}' again later, the index keeps holding '{0}' until you choose otherwise."),
                    repository.CheckedOutBranch,
                    GetName(repository),
                    repository.IndexedBranch)
            },
        };

        var dialogReference = await this.DialogService.ShowAsync<ConfirmDialog>(T("Index the Checked-Out Branch"), dialogParameters, DialogOptions.FULLSCREEN);
        var dialogResult = await dialogReference.Result;
        if (dialogResult is null || dialogResult.Canceled)
            return;

        if (!await this.DataSourceEmbeddingService.IndexCheckedOutGitBranchAsync(this.DataSourceId, repository.RepositoryPath))
            await this.MessageBus.SendWarning(new(AppIcons.INDEX_CHECKED_OUT_BRANCH, TA("Your choice could not be recorded: either AI Studio no longer keeps this repository on its branch, or the index cannot be reached. Please try again once the data source was updated.")));

        await this.BranchChosen.InvokeAsync();
    }
}