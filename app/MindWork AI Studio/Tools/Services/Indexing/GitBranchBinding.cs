using AIStudio.Settings.DataModel;
using AIStudio.Tools.Databases.IndexStore;
using AIStudio.Tools.Git;

namespace AIStudio.Tools.Services.Indexing;

/// <summary>
/// Keeps the Git repositories of a folder data source on the branch the index holds of each, for one run.
/// </summary>
/// <remarks>
/// A data source has no branch of its own: its folder may be a repository, lie inside one, or hold
/// many, as a folder of projects does. So every repository is bound by itself, to the branch the
/// index holds of it. While another branch is checked out, the repository is out of reach, like a
/// folder which cannot be read: its files stay in the index as they are, and none of them counts as
/// gone, cf. FileSourceIndexer.GetGoneFiles. The rest of the data source keeps its index up to date.
/// The same holds while Git is at work in a repository, i.e. while it holds its index.lock: the work
/// tree may then be half the one branch and half the other.
/// <br /><br />
/// A repository is bound the first time a run sees it with a branch checked out. One whose HEAD is
/// detached at that time is indexed as it is, and bound once a branch is checked out. Once the user
/// chose to index the branch checked out instead, the next run binds the repository to whatever
/// branch is checked out by then, and the files gone with the switch leave the index without
/// another question, cf. IsSwitchApproved.
/// <br /><br />
/// What a run learned is written only once the run goes on to change the index, cf. SaveAsync: a
/// run which changes nothing, e.g. since it holds back a removal, binds nothing either.
/// </remarks>
/// <param name="dataSource">The data source.</param>
/// <param name="repositories">The repositories of the data source, as the index stores them.</param>
/// <param name="logger">The logger of the embedding service.</param>
internal sealed class GitBranchBinding(DataSourceLocalDirectory dataSource, IReadOnlyList<GitRepositoryRecord> repositories, ILogger logger)
{
    /// <summary>
    /// How the index stores the repository which holds the whole data source.
    /// </summary>
    public const string WHOLE_SOURCE = "";

    private const int MAX_LOGGED_EXAMPLES = 3;

    private readonly string rootPath = Path.GetFullPath(dataSource.Path);

    private readonly Dictionary<string, GitRepositoryRecord> storedRepositories = repositories.ToDictionary(repository => repository.RepositoryPath, StringComparer.Ordinal);

    private readonly Dictionary<string, GitRepositoryRecord> changedRepositories = new(StringComparer.Ordinal);

    private readonly HashSet<string> seenRepositories = new(StringComparer.Ordinal);

    private readonly List<string> switchedWorkTrees = [];

    private readonly List<GitWorkTreeState> seenWorkTrees = [];

    /// <summary>
    /// The repositories this run leaves out, since another branch is checked out than the index
    /// holds, or since Git is at work in them.
    /// </summary>
    public List<DataSourceHeldGitRepository> HeldRepositories { get; } = [];

    /// <summary>
    /// The work trees this run saw, held or not, so that the watcher of the data source can listen
    /// for a switch of their branch, cf. GitBranchWatch.
    /// </summary>
    public IReadOnlyList<GitWorkTreeState> SeenWorkTrees => this.seenWorkTrees;

    /// <summary>
    /// Reads which branch the index holds of every repository of a data source.
    /// </summary>
    /// <param name="indexStore">The index store.</param>
    /// <param name="dataSource">The data source, whose folder is a local absolute path.</param>
    /// <param name="logger">The logger of the embedding service.</param>
    /// <param name="token">The cancellation token.</param>
    /// <returns>The binding for one run.</returns>
    public static async Task<GitBranchBinding> LoadAsync(IndexStoreClient indexStore, DataSourceLocalDirectory dataSource, ILogger logger, CancellationToken token) =>
        new(dataSource, await indexStore.GetGitRepositoriesAsync(dataSource.Id, token), logger);

    /// <summary>
    /// Decides about the repository which holds the whole data source, if there is one, before the files are listed.
    /// </summary>
    /// <remarks>
    /// The folder of the data source may be a repository, or lie inside one. When that repository is
    /// held, the run must not list anything at all: the folder would look as if the files of the
    /// other branch replaced those of the index, or even empty, should the folder be missing there.
    /// </remarks>
    /// <returns>The repository when it is held, or null when the files may be listed.</returns>
    public DataSourceHeldGitRepository? CheckWholeSource()
    {
        if (GitWorkTree.FindContaining(this.rootPath) is not { } state)
            return null;

        this.seenWorkTrees.Add(state);
        this.seenRepositories.Add(WHOLE_SOURCE);
        return this.Decide(WHOLE_SOURCE, state);
    }

    /// <summary>
    /// Whether the files of a Git work tree in the data source are listed, as the listing asks for every one it reads.
    /// </summary>
    /// <param name="workTreePath">The full path of the work tree.</param>
    /// <returns>True when its files are listed, false when the repository is held.</returns>
    public bool Includes(string workTreePath)
    {
        var repositoryPath = this.ToRepositoryPath(workTreePath);

        // Decided before the listing, cf. CheckWholeSource:
        if (repositoryPath.Length == 0)
            return true;

        // A .git entry which names no Git folder makes no repository, so its folder is listed as any other:
        if (GitWorkTree.TryRead(workTreePath) is not { } state)
            return true;

        this.seenWorkTrees.Add(state);
        this.seenRepositories.Add(repositoryPath);
        return this.Decide(repositoryPath, state) is null;
    }

    /// <summary>
    /// Whether the user agreed to the removal of a file which is gone, since it belongs to a
    /// repository the user chose to index on the branch checked out instead.
    /// </summary>
    /// <param name="filePath">The full path of the file.</param>
    /// <returns>True when the removal needs no further question.</returns>
    public bool IsSwitchApproved(string filePath) => this.switchedWorkTrees.Any(prefix => filePath.StartsWith(prefix, DataSourceEmbeddingManifest.PATH_COMPARISON));

    /// <summary>
    /// Stores what this run learned about the repositories, once it goes on to change the index.
    /// </summary>
    /// <remarks>
    /// A repository which this run did not see, e.g. since it lies inside a held one or below an
    /// excluded folder, keeps its branch, unless its work tree is gone. Then its entry goes, and
    /// should the repository come back, it is bound to the branch checked out by then.
    /// </remarks>
    /// <param name="indexStore">The index store.</param>
    /// <param name="token">The cancellation token.</param>
    public async Task SaveAsync(IndexStoreClient indexStore, CancellationToken token)
    {
        foreach (var repository in this.changedRepositories.Values)
            await indexStore.UpsertGitRepositoryAsync(dataSource.Id, repository, token);

        var goneRepositories = this.storedRepositories.Keys
            .Where(repositoryPath => !this.seenRepositories.Contains(repositoryPath) && !this.WorkTreeExists(repositoryPath))
            .ToList();

        foreach (var repositoryPath in goneRepositories)
            await indexStore.DeleteGitRepositoryAsync(dataSource.Id, repositoryPath, token);

        if (this.changedRepositories.Count == 0 && goneRepositories.Count == 0)
            return;

        logger.LogInformation(
            "Stored the branches of the Git repositories of data source '{DataSourceName}' ({DataSourceId}). Bound={BoundRepositories}, Forgotten={ForgottenRepositories}, BoundExamples={BoundExamples}.",
            dataSource.Name,
            dataSource.Id,
            this.changedRepositories.Count,
            goneRepositories.Count,
            string.Join(", ", this.changedRepositories.Values.Take(MAX_LOGGED_EXAMPLES).Select(repository => $"'{repository.RepositoryPath}' on '{repository.IndexedBranch}'")));
    }

    private DataSourceHeldGitRepository? Decide(string repositoryPath, GitWorkTreeState state)
    {
        var stored = this.storedRepositories.GetValueOrDefault(repositoryPath);
        if (state.IsGitAtWork)
            return this.Hold(repositoryPath, state, stored);

        //
        // Seen for the first time, the repository is bound to its branch. With a detached HEAD, it is
        // indexed as it is, and waits for a branch to be bound to:
        //
        if (stored is null)
        {
            if (state.Branch is { } firstBranch)
                this.changedRepositories[repositoryPath] = new(repositoryPath, firstBranch, null);

            return null;
        }

        // The user chose to index the branch checked out, whichever it is by now:
        if (stored.SwitchApprovedUtc is not null && state.Branch is { } chosenBranch)
        {
            this.changedRepositories[repositoryPath] = new(repositoryPath, chosenBranch, null);
            this.switchedWorkTrees.Add(FileSourceIndexer.AsDirectoryPrefix(state.WorkTreePath));
            return null;
        }

        return string.Equals(stored.IndexedBranch, state.Branch, StringComparison.Ordinal) ? null : this.Hold(repositoryPath, state, stored);
    }

    private DataSourceHeldGitRepository Hold(string repositoryPath, GitWorkTreeState state, GitRepositoryRecord? stored)
    {
        var held = new DataSourceHeldGitRepository(state.WorkTreePath, repositoryPath, stored?.IndexedBranch, state.Branch, state.IsGitAtWork);
        this.HeldRepositories.Add(held);
        return held;
    }

    /// <summary>
    /// Turns the folder of a work tree into the path the index stores it under.
    /// </summary>
    /// <param name="workTreePath">The full path of the work tree.</param>
    /// <returns>The path relative to the folder of the data source, with / between folders, or WHOLE_SOURCE for the folder itself.</returns>
    private string ToRepositoryPath(string workTreePath)
    {
        var relativePath = Path.GetRelativePath(this.rootPath, workTreePath);
        return relativePath is "." ? WHOLE_SOURCE : relativePath.Replace(Path.DirectorySeparatorChar, '/');
    }

    private bool WorkTreeExists(string repositoryPath) => repositoryPath.Length > 0 && GitWorkTree.TryRead(Path.Combine(this.rootPath, repositoryPath.Replace('/', Path.DirectorySeparatorChar))) is not null;
}