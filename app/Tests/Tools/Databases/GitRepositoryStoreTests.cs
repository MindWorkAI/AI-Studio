using AIStudio.Tools.Databases.IndexStore;

namespace AIStudio.Tests.Tools.Databases;

/// <summary>
/// Checks what the index keeps about the Git repositories of a folder data source.
/// </summary>
/// <remarks>
/// The branch stored for a repository decides which of its files the index keeps while another
/// branch is checked out. These tests run against a real SQLite file, migrated the way the app
/// migrates its own, because only that applies the cascades.
/// </remarks>
[TestFixture]
public sealed class GitRepositoryStoreTests
{
    private const string DATA_SOURCE_ID = "4a8b2c6d-1e3f-4a5b-8c7d-9e0f1a2b3c4d";

    private const string OTHER_DATA_SOURCE_ID = "5b9c3d7e-2f4a-4b6c-9d8e-0f1a2b3c4d5e";

    private static readonly CancellationToken TOKEN = CancellationToken.None;

    private TemporaryIndexStore store = null!;

    private IndexStoreClient Client => this.store.Client;

    [SetUp]
    public async Task CreateDataSourcesAsync()
    {
        this.store = await TemporaryIndexStore.CreateAsync();
        await this.Client.UpsertDataSourceAsync(DATA_SOURCE_ID, "LOCAL_DIRECTORY", "b0a4c4d2-1f3e-4f0a-8c9d-5a6b7c8d9e01", "signature", string.Empty, 3, TOKEN);
        await this.Client.UpsertDataSourceAsync(OTHER_DATA_SOURCE_ID, "LOCAL_DIRECTORY", "b0a4c4d2-1f3e-4f0a-8c9d-5a6b7c8d9e01", "signature", string.Empty, 3, TOKEN);
    }

    [TearDown]
    public async Task DeleteStoreAsync() => await this.store.DisposeAsync();

    [Test]
    public async Task ADataSourceWithoutRepositoriesKnowsNone()
    {
        Assert.That(await this.Client.GetGitRepositoriesAsync(DATA_SOURCE_ID, TOKEN), Is.Empty);
    }

    [Test]
    public async Task RepositoriesAreStoredPerDataSourceAndOrderedByTheirFolder()
    {
        var approvedUtc = new DateTimeOffset(2026, 12, 19, 10, 30, 0, TimeSpan.Zero);
        await this.Client.UpsertGitRepositoryAsync(DATA_SOURCE_ID, new("tools/ä-repo", "feature/日本", null), TOKEN);
        await this.Client.UpsertGitRepositoryAsync(DATA_SOURCE_ID, new("app", "main", approvedUtc), TOKEN);
        await this.Client.UpsertGitRepositoryAsync(OTHER_DATA_SOURCE_ID, new(string.Empty, "develop", null), TOKEN);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(await this.Client.GetGitRepositoriesAsync(DATA_SOURCE_ID, TOKEN), Is.EqualTo(new GitRepositoryRecord[]
            {
                new("app", "main", approvedUtc),
                new("tools/ä-repo", "feature/日本", null),
            }));
            Assert.That(await this.Client.GetGitRepositoriesAsync(OTHER_DATA_SOURCE_ID, TOKEN), Is.EqualTo(new GitRepositoryRecord[] { new(string.Empty, "develop", null) }), "An empty folder stands for a repository which holds the whole data source.");
        }
    }

    [Test]
    public async Task StoringARepositoryAgainChangesIt()
    {
        await this.Client.UpsertGitRepositoryAsync(DATA_SOURCE_ID, new("app", "main", new DateTimeOffset(2026, 12, 19, 10, 30, 0, TimeSpan.Zero)), TOKEN);

        await this.Client.UpsertGitRepositoryAsync(DATA_SOURCE_ID, new("app", "release", null), TOKEN);

        Assert.That(await this.Client.GetGitRepositoriesAsync(DATA_SOURCE_ID, TOKEN), Is.EqualTo(new GitRepositoryRecord[] { new("app", "release", null) }));
    }

    [Test]
    public async Task ChoosingTheCheckedOutBranchKeepsTheIndexedOneUntilTheNextRun()
    {
        var approvedUtc = new DateTimeOffset(2026, 12, 19, 21, 15, 0, TimeSpan.Zero);
        await this.Client.UpsertGitRepositoryAsync(DATA_SOURCE_ID, new("tools/ä-repo", "main", null), TOKEN);
        await this.Client.UpsertGitRepositoryAsync(OTHER_DATA_SOURCE_ID, new("tools/ä-repo", "main", null), TOKEN);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(await this.Client.ApproveGitBranchSwitchAsync(DATA_SOURCE_ID, "tools/ä-repo", approvedUtc, TOKEN), Is.True);
            Assert.That(await this.Client.ApproveGitBranchSwitchAsync(DATA_SOURCE_ID, "tools/unknown", approvedUtc, TOKEN), Is.False, "Only a repository the index holds can switch its branch.");
            Assert.That(await this.Client.GetGitRepositoriesAsync(DATA_SOURCE_ID, TOKEN), Is.EqualTo(new GitRepositoryRecord[] { new("tools/ä-repo", "main", approvedUtc) }), "The index still holds the files of main until the run binds the branch checked out.");
            Assert.That(await this.Client.GetGitRepositoriesAsync(OTHER_DATA_SOURCE_ID, TOKEN), Is.EqualTo(new GitRepositoryRecord[] { new("tools/ä-repo", "main", null) }));
        }
    }

    [Test]
    public async Task RepositoriesCanBeForgottenOneByOneOrAllAtOnce()
    {
        await this.Client.UpsertGitRepositoryAsync(DATA_SOURCE_ID, new("app", "main", null), TOKEN);
        await this.Client.UpsertGitRepositoryAsync(DATA_SOURCE_ID, new("docs", "main", null), TOKEN);
        await this.Client.UpsertGitRepositoryAsync(OTHER_DATA_SOURCE_ID, new("app", "main", null), TOKEN);

        await this.Client.DeleteGitRepositoryAsync(DATA_SOURCE_ID, "app", TOKEN);
        Assert.That(await this.Client.GetGitRepositoriesAsync(DATA_SOURCE_ID, TOKEN), Is.EqualTo(new GitRepositoryRecord[] { new("docs", "main", null) }));

        await this.Client.DeleteGitRepositoriesAsync(DATA_SOURCE_ID, TOKEN);
        using (Assert.EnterMultipleScope())
        {
            Assert.That(await this.Client.GetGitRepositoriesAsync(DATA_SOURCE_ID, TOKEN), Is.Empty);
            Assert.That(await this.Client.GetGitRepositoriesAsync(OTHER_DATA_SOURCE_ID, TOKEN), Has.Count.EqualTo(1), "Another data source keeps its repositories.");
        }
    }

    [Test]
    public async Task DeletingTheDataSourceTakesItsRepositoriesAlong()
    {
        await this.Client.UpsertGitRepositoryAsync(DATA_SOURCE_ID, new("app", "main", null), TOKEN);

        await this.Client.DeleteDataSourceAsync(DATA_SOURCE_ID, TOKEN);

        Assert.That(await this.Client.GetGitRepositoriesAsync(DATA_SOURCE_ID, TOKEN), Is.Empty, "A rebuild of the index binds every repository anew, to the branch checked out by then.");
    }
}