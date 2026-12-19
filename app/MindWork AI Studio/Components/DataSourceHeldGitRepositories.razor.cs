using AIStudio.Dialogs;
using AIStudio.Tools.Services;

using Microsoft.AspNetCore.Components;

using DialogOptions = AIStudio.Dialogs.DialogOptions;

namespace AIStudio.Components;

/// <summary>
/// Lists the Git repositories of a folder data source which the index keeps as they are, and lets
/// the user index the branch checked out in one of them instead.
/// </summary>
/// <remarks>
/// A repository is kept while another branch is checked out than the index holds, or while Git is
/// at work in it, cf. GitBranchBinding. Its files stay searchable as the index holds them. Indexing
/// the branch checked out instead removes the files missing there and prepares the new ones, which
/// costs money with a cloud embedding provider, so the user is asked first.
/// </remarks>
public partial class DataSourceHeldGitRepositories : MSGComponentBase
{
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

    private IEnumerable<DataSourceGitRepository> KeptRepositories => this.Repositories.Where(repository => repository.State.IsKept);

    /// <summary>
    /// Called once the user chose to index the branch checked out in a repository, so that the page shows the run.
    /// </summary>
    [Parameter]
    public EventCallback BranchChosen { get; set; }

    private static string GetName(DataSourceGitRepository repository) => Path.GetFileName(Path.TrimEndingDirectorySeparator(repository.WorkTreePath));

    private string GetCheckedOutText(DataSourceGitRepository repository) => repository switch
    {
        { State: DataSourceGitRepositoryState.KEPT_GIT_AT_WORK } => T("Git is at work"),
        { CheckedOutBranch: { } branch } => branch,
        _ => T("No branch (detached HEAD)"),
    };

    private string GetIndexedText(DataSourceGitRepository repository) => repository.IndexedBranch ?? T("Not bound to a branch yet");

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