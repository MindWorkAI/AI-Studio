using AIStudio.Tools.Git;

namespace AIStudio.Tools.Services.Indexing;

/// <summary>
/// What the watcher of a folder data source listens for in the Git folders of its repositories, so
/// that a switch of the branch starts a run, cf. GitBranchBinding.
/// </summary>
/// <remarks>
/// Git writes HEAD when it switches the branch, after the files of the work tree. Those files start
/// a run on their own, which may come too early to see the switch; the changed HEAD starts another
/// one, which then holds the repository. HEAD counts only directly in the Git folder of a repository
/// the last run saw: logs/HEAD changes with every commit.
/// <br /><br />
/// Git creates index.lock and renames it to index with almost every command, e.g. whenever an IDE
/// asks for the status. So the lock counts only in a repository the last run held since Git was at
/// work: once the lock is gone, the next run takes the repository in again.
/// <br /><br />
/// The watcher of the data source sees the Git folders inside its folder. Every other one, e.g. of
/// a repository which holds the folder, or of a linked work tree, needs a flat watcher of its own,
/// cf. GetUnwatchedDirectories.
/// </remarks>
internal sealed class GitBranchWatch
{
    private const string HEAD_FILE_NAME = "HEAD";

    private const string INDEX_LOCK_FILE_NAME = "index.lock";

    private readonly HashSet<string> gitDirectories;

    private readonly HashSet<string> gitDirectoriesAtWork;

    private GitBranchWatch(HashSet<string> gitDirectories, HashSet<string> gitDirectoriesAtWork)
    {
        this.gitDirectories = gitDirectories;
        this.gitDirectoriesAtWork = gitDirectoriesAtWork;
    }

    /// <summary>
    /// Listens for the work trees a run saw.
    /// </summary>
    /// <param name="workTrees">The work trees the run saw, held or not.</param>
    /// <returns>What to listen for.</returns>
    public static GitBranchWatch Of(IEnumerable<GitWorkTreeState> workTrees)
    {
        var gitDirectories = new HashSet<string>(PathTools.COMPARER);
        var gitDirectoriesAtWork = new HashSet<string>(PathTools.COMPARER);
        foreach (var workTree in workTrees)
        {
            var gitDirectory = Normalize(workTree.GitDirectory);
            gitDirectories.Add(gitDirectory);
            if (workTree.IsGitAtWork)
                gitDirectoriesAtWork.Add(gitDirectory);
        }

        return new(gitDirectories, gitDirectoriesAtWork);
    }

    /// <summary>
    /// Whether a change a watcher reported may have switched the branch of a repository, or ended the work of Git there.
    /// </summary>
    /// <param name="args">The change.</param>
    /// <returns>True when the data source needs a run.</returns>
    public bool IsRelevant(FileSystemEventArgs args) => this.IsRelevantPath(args.FullPath) || args is RenamedEventArgs renamedArgs && this.IsRelevantPath(renamedArgs.OldFullPath);

    /// <summary>
    /// Whether a change of the given path may have switched the branch of a repository, or ended the work of Git there.
    /// </summary>
    /// <param name="path">The full path the watcher reported.</param>
    /// <returns>True when the data source needs a run.</returns>
    public bool IsRelevantPath(string path)
    {
        var fileName = Path.GetFileName(path);
        var isHead = string.Equals(fileName, HEAD_FILE_NAME, StringComparison.Ordinal);
        if (!isHead && !string.Equals(fileName, INDEX_LOCK_FILE_NAME, StringComparison.Ordinal))
            return false;

        if (Path.GetDirectoryName(path) is not { Length: > 0 } directory)
            return false;

        var gitDirectory = Normalize(directory);
        return isHead ? this.gitDirectories.Contains(gitDirectory) : this.gitDirectoriesAtWork.Contains(gitDirectory);
    }

    /// <summary>
    /// Finds the Git folders the watcher of the data source does not see.
    /// </summary>
    /// <param name="rootPath">The folder of the data source.</param>
    /// <param name="includeSubdirectories">Whether its watcher sees the subfolders as well.</param>
    /// <returns>The Git folders which need a watcher of their own, in a stable order.</returns>
    public IReadOnlyList<string> GetUnwatchedDirectories(string rootPath, bool includeSubdirectories) => this.gitDirectories
        .Where(gitDirectory => !includeSubdirectories || !PathTools.IsInsideDirectory(rootPath, gitDirectory))
        .Order(PathTools.COMPARER)
        .ToList();

    private static string Normalize(string path) => Path.TrimEndingDirectorySeparator(Path.GetFullPath(path));
}