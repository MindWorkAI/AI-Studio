namespace AIStudio.Tools.Databases.IndexStore;

/// <remarks>
/// The Git repositories of a folder data source, each with the branch the index holds of it. A
/// repository is addressed by its folder, relative to the folder of the data source. Deleting the
/// data source, or rebuilding its index, takes them along.
/// </remarks>
public abstract partial class IndexStoreClient
{
    /// <summary>
    /// Reads the Git repositories of a data source and the branch the index holds of each.
    /// </summary>
    /// <param name="dataSourceId">The data source.</param>
    /// <param name="token">The cancellation token.</param>
    /// <returns>The repositories, ordered by their folder.</returns>
    public abstract Task<IReadOnlyList<GitRepositoryRecord>> GetGitRepositoriesAsync(string dataSourceId, CancellationToken token);

    /// <summary>
    /// Stores a Git repository of a data source, or changes what is stored about it.
    /// </summary>
    /// <param name="dataSourceId">The data source.</param>
    /// <param name="repository">The repository, identified by its folder.</param>
    /// <param name="token">The cancellation token.</param>
    public abstract Task UpsertGitRepositoryAsync(string dataSourceId, GitRepositoryRecord repository, CancellationToken token);

    /// <summary>
    /// Records that the user chose to index the branch checked out in a Git repository instead of the one the index holds.
    /// </summary>
    /// <remarks>
    /// The branch stays as it is: the next run binds the repository to whichever branch is checked
    /// out by then, so the store never names a branch whose files the index does not hold.
    /// </remarks>
    /// <param name="dataSourceId">The data source.</param>
    /// <param name="repositoryPath">The folder of the repository, relative to the folder of the data source.</param>
    /// <param name="approvedUtc">When the user chose so.</param>
    /// <param name="token">The cancellation token.</param>
    /// <returns>True when the choice was recorded, false when the index holds no such repository.</returns>
    public abstract Task<bool> ApproveGitBranchSwitchAsync(string dataSourceId, string repositoryPath, DateTimeOffset approvedUtc, CancellationToken token);

    /// <summary>
    /// Forgets a Git repository which is gone from the data source.
    /// </summary>
    /// <param name="dataSourceId">The data source.</param>
    /// <param name="repositoryPath">The folder of the repository, relative to the folder of the data source.</param>
    /// <param name="token">The cancellation token.</param>
    public abstract Task DeleteGitRepositoryAsync(string dataSourceId, string repositoryPath, CancellationToken token);

    /// <summary>
    /// Forgets every Git repository of a data source, e.g. once its repositories no longer keep their branch.
    /// </summary>
    /// <param name="dataSourceId">The data source.</param>
    /// <param name="token">The cancellation token.</param>
    public abstract Task DeleteGitRepositoriesAsync(string dataSourceId, CancellationToken token);
}