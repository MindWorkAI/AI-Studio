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