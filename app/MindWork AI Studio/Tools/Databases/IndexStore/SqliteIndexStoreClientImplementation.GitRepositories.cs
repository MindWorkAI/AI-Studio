using Microsoft.EntityFrameworkCore;

namespace AIStudio.Tools.Databases.IndexStore;

public sealed partial class SqliteIndexStoreClientImplementation
{
    public override async Task<IReadOnlyList<GitRepositoryRecord>> GetGitRepositoriesAsync(string dataSourceId, CancellationToken token)
    {
        await using var context = this.CreateContext();
        var repositories = await context.GitRepositories
            .AsNoTracking()
            .Where(repository => repository.DataSourceId == dataSourceId)
            .ToListAsync(token);

        return repositories
            .OrderBy(repository => repository.RepositoryPath, StringComparer.Ordinal)
            .Select(repository => new GitRepositoryRecord(repository.RepositoryPath, repository.IndexedBranch, repository.SwitchApprovedUtc))
            .ToList();
    }

    public override async Task UpsertGitRepositoryAsync(string dataSourceId, GitRepositoryRecord repository, CancellationToken token)
    {
        ArgumentException.ThrowIfNullOrEmpty(repository.IndexedBranch);

        await using var context = this.CreateContext();
        var entity = await context.GitRepositories.FirstOrDefaultAsync(stored => stored.DataSourceId == dataSourceId && stored.RepositoryPath == repository.RepositoryPath, token);
        if (entity is null)
        {
            entity = new GitRepositoryEntity
            {
                DataSourceId = dataSourceId,
                RepositoryPath = repository.RepositoryPath,
            };
            context.GitRepositories.Add(entity);
        }

        entity.IndexedBranch = repository.IndexedBranch;
        entity.SwitchApprovedUtc = repository.SwitchApprovedUtc;
        await context.SaveChangesAsync(token);
    }

    public override async Task<bool> ApproveGitBranchSwitchAsync(string dataSourceId, string repositoryPath, DateTimeOffset approvedUtc, CancellationToken token)
    {
        await using var context = this.CreateContext();
        var approved = await context.GitRepositories
            .Where(repository => repository.DataSourceId == dataSourceId && repository.RepositoryPath == repositoryPath)
            .ExecuteUpdateAsync(setters => setters.SetProperty(repository => repository.SwitchApprovedUtc, approvedUtc), token);

        return approved > 0;
    }

    public override async Task DeleteGitRepositoryAsync(string dataSourceId, string repositoryPath, CancellationToken token)
    {
        await using var context = this.CreateContext();
        await context.GitRepositories
            .Where(repository => repository.DataSourceId == dataSourceId && repository.RepositoryPath == repositoryPath)
            .ExecuteDeleteAsync(token);
    }

    public override async Task DeleteGitRepositoriesAsync(string dataSourceId, CancellationToken token)
    {
        await using var context = this.CreateContext();
        await context.GitRepositories
            .Where(repository => repository.DataSourceId == dataSourceId)
            .ExecuteDeleteAsync(token);
    }
}