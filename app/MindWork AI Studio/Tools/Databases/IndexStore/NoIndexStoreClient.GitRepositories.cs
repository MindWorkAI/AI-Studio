namespace AIStudio.Tools.Databases.IndexStore;

public sealed partial class NoIndexStoreClient
{
    public override Task<IReadOnlyList<GitRepositoryRecord>> GetGitRepositoriesAsync(string dataSourceId, CancellationToken token) => Task.FromResult<IReadOnlyList<GitRepositoryRecord>>([]);

    public override Task UpsertGitRepositoryAsync(string dataSourceId, GitRepositoryRecord repository, CancellationToken token) => Task.CompletedTask;

    public override Task<bool> ApproveGitBranchSwitchAsync(string dataSourceId, string repositoryPath, DateTimeOffset approvedUtc, CancellationToken token) => Task.FromResult(false);

    public override Task DeleteGitRepositoryAsync(string dataSourceId, string repositoryPath, CancellationToken token) => Task.CompletedTask;

    public override Task DeleteGitRepositoriesAsync(string dataSourceId, CancellationToken token) => Task.CompletedTask;
}