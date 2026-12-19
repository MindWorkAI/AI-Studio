using AIStudio.Tools.Git;

namespace AIStudio.Tools.Services.Indexing;

internal sealed partial class FileSourceIndexer
{
    /// <summary>
    /// What the watchers of each folder data source listen for in its Git folders, by the id of the data source.
    /// </summary>
    private readonly Dictionary<string, GitBranchWatchRegistration> gitBranchWatches = new(StringComparer.OrdinalIgnoreCase);

    private readonly Lock gitBranchWatchLock = new();

    /// <summary>
    /// Listens for a switch of the branch in the Git repositories a run of a folder data source saw, cf. GitBranchWatch.
    /// </summary>
    /// <remarks>
    /// Every run of a folder data source calls this: its repositories come and go while its settings
    /// stay the same, so its watcher cannot know them up front. A data source without a watcher, e.g.
    /// since the automatic refresh is off, listens for nothing.
    /// </remarks>
    /// <param name="dataSourceId">The id of the data source.</param>
    /// <param name="workTrees">The work trees the run saw, or null when the data source keeps no branches.</param>
    private void WatchGitBranches(string dataSourceId, IReadOnlyCollection<GitWorkTreeState>? workTrees)
    {
        GitBranchWatchRegistration? replacedRegistration;
        lock (this.gitBranchWatchLock)
        {
            if (workTrees is null || !this.watchers.TryGetValue(dataSourceId, out var registration))
            {
                this.gitBranchWatches.Remove(dataSourceId, out replacedRegistration);
            }
            else
            {
                var watch = GitBranchWatch.Of(workTrees);
                var directories = watch.GetUnwatchedDirectories(registration.Configuration.RootPath, registration.Configuration.IncludeSubdirectories);
                if (this.gitBranchWatches.TryGetValue(dataSourceId, out var existingRegistration) && existingRegistration.Directories.SequenceEqual(directories, PathTools.COMPARER))
                {
                    this.gitBranchWatches[dataSourceId] = existingRegistration with { Watch = watch };
                    return;
                }

                var directoryWatchers = directories
                    .Select(directory => this.CreateGitDirectoryWatcher(dataSourceId, directory))
                    .OfType<FileSystemWatcher>()
                    .ToList();

                this.gitBranchWatches.Remove(dataSourceId, out replacedRegistration);
                this.gitBranchWatches[dataSourceId] = new GitBranchWatchRegistration(watch, directories, directoryWatchers);
                if (directories.Count > 0)
                    logger.LogInformation(
                        "Watching {GitDirectories} Git folder(s) outside the folder of data source '{DataSourceId}' for a switch of the branch, e.g. '{GitDirectory}'.",
                        directories.Count,
                        dataSourceId,
                        directories[0]);
            }
        }

        DisposeWatchers(replacedRegistration);
    }

    /// <summary>
    /// Stops listening for a switch of the branch in the Git repositories of a data source.
    /// </summary>
    /// <param name="dataSourceId">The id of the data source.</param>
    private void ForgetGitBranchWatch(string dataSourceId)
    {
        GitBranchWatchRegistration? registration;
        lock (this.gitBranchWatchLock)
            this.gitBranchWatches.Remove(dataSourceId, out registration);

        DisposeWatchers(registration);
    }

    /// <summary>
    /// Stops listening for a switch of the branch in the Git repositories of all data sources.
    /// </summary>
    private void ForgetAllGitBranchWatches()
    {
        List<GitBranchWatchRegistration> registrations;
        lock (this.gitBranchWatchLock)
        {
            registrations = this.gitBranchWatches.Values.ToList();
            this.gitBranchWatches.Clear();
        }

        foreach (var registration in registrations)
            DisposeWatchers(registration);
    }

    /// <summary>
    /// Whether a change a watcher reported may have switched the branch of a Git repository of the data source, or ended the work of Git there.
    /// </summary>
    /// <param name="dataSourceId">The id of the data source.</param>
    /// <param name="args">The change.</param>
    /// <returns>True when the data source needs a run.</returns>
    internal bool IsGitBranchEvent(string dataSourceId, FileSystemEventArgs args)
    {
        GitBranchWatch? watch;
        lock (this.gitBranchWatchLock)
            watch = this.gitBranchWatches.GetValueOrDefault(dataSourceId)?.Watch;

        return watch?.IsRelevant(args) is true;
    }

    /// <summary>
    /// The Git folders which a data source watches on their own, since its watcher does not see them.
    /// </summary>
    /// <param name="dataSourceId">The id of the data source.</param>
    /// <returns>The Git folders, or an empty list when the data source listens for no branches.</returns>
    internal IReadOnlyList<string> GetWatchedGitDirectories(string dataSourceId)
    {
        lock (this.gitBranchWatchLock)
            return this.gitBranchWatches.GetValueOrDefault(dataSourceId)?.Directories ?? [];
    }

    private FileSystemWatcher? CreateGitDirectoryWatcher(string dataSourceId, string gitDirectory)
    {
        try
        {
            //
            // HEAD and index.lock lie directly in the Git folder. Its subfolders, such as objects or
            // logs, change with every fetch and commit, and none of their changes switches a branch:
            //
            var watcher = new FileSystemWatcher(gitDirectory)
            {
                Filter = "*",
                IncludeSubdirectories = false,
                NotifyFilter = NotifyFilters.FileName | NotifyFilters.LastWrite | NotifyFilters.CreationTime | NotifyFilters.Size,
            };

            watcher.Changed += (_, args) => this.OnGitDirectoryChanged(dataSourceId, args);
            watcher.Deleted += (_, args) => this.OnGitDirectoryChanged(dataSourceId, args);
            watcher.Created += (_, args) => this.OnGitDirectoryChanged(dataSourceId, args);
            watcher.Renamed += (_, args) => this.OnGitDirectoryChanged(dataSourceId, args);
            watcher.Error += (_, args) =>
            {
                logger.LogWarning(args.GetException(), "The watcher of the Git folder '{GitDirectory}' of data source '{DataSourceId}' failed. The next run creates it anew.", gitDirectory, dataSourceId);
                this.ForgetGitBranchWatch(dataSourceId);
                this.ScheduleWatchedDataSourceRefresh(dataSourceId);
            };
            watcher.EnableRaisingEvents = true;
            return watcher;
        }
        catch (Exception exception)
        {
            logger.LogWarning(exception, "Failed to watch the Git folder '{GitDirectory}' of data source '{DataSourceId}'. A switch of its branch shows once a file of the data source changes.", gitDirectory, dataSourceId);
            return null;
        }
    }

    private void OnGitDirectoryChanged(string dataSourceId, FileSystemEventArgs args) => this.OnDataSourceChanged(dataSourceId, args, this.IsGitBranchEvent(dataSourceId, args));

    private static void DisposeWatchers(GitBranchWatchRegistration? registration)
    {
        if (registration is null)
            return;

        foreach (var watcher in registration.Watchers)
            watcher.Dispose();
    }

    private sealed record GitBranchWatchRegistration(GitBranchWatch Watch, IReadOnlyList<string> Directories, IReadOnlyList<FileSystemWatcher> Watchers);
}