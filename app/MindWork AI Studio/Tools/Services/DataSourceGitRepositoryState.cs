namespace AIStudio.Tools.Services;

/// <summary>
/// What the index of a folder data source does with one of its Git repositories, cf. GitBranchBinding.
/// </summary>
public enum DataSourceGitRepositoryState
{
    /// <summary>
    /// The data source does not keep its repositories on a branch, cf. DataSourceLocalDirectory.PinGitBranches:
    /// the index holds whichever branch is checked out, and a switch removes and embeds what changed with it.
    /// </summary>
    FOLLOWS_CHECKOUT,

    /// <summary>
    /// The branch the index holds is checked out, so the files of the repository are kept up to date.
    /// </summary>
    ON_INDEXED_BRANCH,

    /// <summary>
    /// The repository had no branch checked out whenever a run saw it, e.g. since its HEAD is
    /// detached. Its files are indexed as they are, until a branch is checked out to bind it to.
    /// </summary>
    NOT_BOUND_YET,

    /// <summary>
    /// Another branch is checked out than the index holds, so the index keeps the files of the
    /// repository as they are, until the branch it holds is back.
    /// </summary>
    KEPT_OTHER_BRANCH,

    /// <summary>
    /// Git is at work in the repository, i.e. it holds its index.lock, so the index keeps the files
    /// of the repository as they are, until Git is done.
    /// </summary>
    KEPT_GIT_AT_WORK,
}