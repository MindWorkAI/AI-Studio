using System.Collections.Concurrent;

using AIStudio.Settings;
using AIStudio.Settings.DataModel;
using AIStudio.Tools.Media;

namespace AIStudio.Tools.Services.Indexing;

internal sealed partial class FileSourceIndexer
{
    private const int WATCHER_DEBOUNCE_SECONDS = 2;

    /// <summary>
    /// How long the changes of a data source are counted after the one which was logged, before their summary is logged.
    /// </summary>
    private const int WATCHER_SUMMARY_SECONDS = 30;

    private readonly WatcherChangeTally watcherChangeTally = new();
    private readonly ConcurrentDictionary<string, DataSourceWatcherRegistration> watchers = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, CancellationTokenSource> watcherDebounceTokens = new(StringComparer.OrdinalIgnoreCase);
    private readonly Lock watcherDebounceLock = new();

    /// <summary>
    /// The data sources handed in last, by their id. A watcher which failed is created anew from here.
    /// </summary>
    private IReadOnlyDictionary<string, IIndexedDataSource> trackedSources = new Dictionary<string, IIndexedDataSource>(StringComparer.OrdinalIgnoreCase);

    /// <summary>
    /// How to ask the embedding service for a run, as handed in last.
    /// </summary>
    private Func<string, DataSourceEmbeddingRefreshMode, Task> requestRunCallback = (_, _) => Task.CompletedTask;

    /// <inheritdoc />
    public void TrackChanges(IReadOnlyCollection<IIndexedDataSource> dataSources, Func<string, DataSourceEmbeddingRefreshMode, Task> requestRun)
    {
        this.requestRunCallback = requestRun;

        var supportedSources = dataSources
            .Where(this.Supports)
            .ToDictionary(source => source.Id, StringComparer.OrdinalIgnoreCase);

        this.trackedSources = supportedSources;

        foreach (var existingWatcherId in this.watchers.Keys.Except(supportedSources.Keys, StringComparer.OrdinalIgnoreCase).ToList())
            this.StopTracking(existingWatcherId);

        foreach (var dataSource in supportedSources.Values)
            this.EnsureWatcher(dataSource);
    }

    /// <inheritdoc />
    public void StopTracking(string dataSourceId)
    {
        this.CancelPendingWatcherRefresh(dataSourceId);

        if (this.watchers.TryRemove(dataSourceId, out var registration))
            registration.Watcher.Dispose();

        this.ForgetGitBranchWatch(dataSourceId);
    }

    /// <inheritdoc />
    public void StopTrackingAll()
    {
        foreach (var watcherId in this.watchers.Keys.ToList())
            this.StopTracking(watcherId);
    }

    /// <inheritdoc />
    public void Dispose()
    {
        this.CancelAllPendingWatcherRefreshes();

        foreach (var registration in this.watchers.Values)
            registration.Watcher.Dispose();

        this.watchers.Clear();
        this.ForgetAllGitBranchWatches();
    }

    private void EnsureWatcher(IDataSourceBase dataSource)
    {
        if (!settingsManager.ConfigurationData.App.DataSourceIndexing.AutomaticRefresh)
            return;

        var configuration = GetWatchConfiguration(dataSource);
        if (configuration is null)
            return;

        if (this.watchers.TryGetValue(dataSource.Id, out var existingRegistration))
        {
            if (IsSameWatchConfiguration(existingRegistration.Configuration, configuration))
                return;

            this.StopTracking(dataSource.Id);
        }

        var watcher = this.CreateWatcher(dataSource.Id, configuration);
        if (watcher is null)
            return;

        if (!this.watchers.TryAdd(dataSource.Id, new DataSourceWatcherRegistration(watcher, configuration)))
            watcher.Dispose();
    }

    private FileSystemWatcher? CreateWatcher(string dataSourceId, DataSourceWatcherConfiguration configuration)
    {
        try
        {
            var watcher = new FileSystemWatcher(configuration.RootPath)
            {
                // Filtering in managed code keeps rename events reliable: a native filter for one
                // file may suppress the event when that file is renamed to a different name.
                Filter = "*",
                IncludeSubdirectories = configuration.IncludeSubdirectories,
                NotifyFilter = NotifyFilters.FileName | NotifyFilters.DirectoryName | NotifyFilters.LastWrite | NotifyFilters.CreationTime | NotifyFilters.Size,
            };

            watcher.Changed += (_, args) => this.OnWatchedDataSourceChanged(dataSourceId, configuration, args);
            watcher.Deleted += (_, args) => this.OnWatchedDataSourceChanged(dataSourceId, configuration, args);
            watcher.Created += (_, args) => this.OnWatchedDataSourceChanged(dataSourceId, configuration, args);
            watcher.Renamed += (_, args) => this.OnWatchedDataSourceChanged(dataSourceId, configuration, args);
            watcher.Error += (_, args) =>
            {
                logger.LogWarning(args.GetException(), "The file watcher for data source '{DataSourceId}' failed. Recreating it.", dataSourceId);
                this.StopTracking(dataSourceId);
                this.EnsureWatcher(dataSourceId);
                this.ScheduleWatchedDataSourceRefresh(dataSourceId);
            };
            watcher.EnableRaisingEvents = true;
            return watcher;
        }
        catch (Exception exception)
        {
            logger.LogWarning(exception, "Failed to create file watcher for data source '{DataSourceId}' at '{RootPath}'.", dataSourceId, configuration.RootPath);
            return null;
        }
    }

    private void OnWatchedDataSourceChanged(string dataSourceId, DataSourceWatcherConfiguration configuration, FileSystemEventArgs args) =>
        this.OnDataSourceChanged(dataSourceId, args, this.IsGitBranchEvent(dataSourceId, args) || IsRelevantWatcherEvent(configuration, args));

    private void OnDataSourceChanged(string dataSourceId, FileSystemEventArgs args, bool isRelevant)
    {
        //
        // Only the first change of a burst gets a line of its own, and the others are counted,
        // cf. WatcherChangeTally:
        //
        if (this.watcherChangeTally.Count(dataSourceId, args.FullPath, isRelevant))
        {
            if (isRelevant)
                logger.LogDebug(
                    "Detected relevant file system change for data source '{DataSourceId}' at '{Path}' (event={ChangeType}). Scheduling a debounced embedding run. Further changes within {Seconds} s are summarized.",
                    dataSourceId,
                    args.FullPath,
                    args.ChangeType,
                    WATCHER_SUMMARY_SECONDS);
            else
                logger.LogDebug(
                    "Ignoring file system change for data source '{DataSourceId}' at '{Path}' (event={ChangeType}) because the path is not part of the RAG index. Further changes within {Seconds} s are summarized.",
                    dataSourceId,
                    args.FullPath,
                    args.ChangeType,
                    WATCHER_SUMMARY_SECONDS);

            this.ScheduleWatcherSummary(dataSourceId);
        }

        if (isRelevant)
            this.ScheduleWatchedDataSourceRefresh(dataSourceId);
    }

    private void ScheduleWatcherSummary(string dataSourceId)
    {
        Task.Run(async () =>
        {
            await Task.Delay(TimeSpan.FromSeconds(WATCHER_SUMMARY_SECONDS));
            var counts = this.watcherChangeTally.Close(dataSourceId);
            if (counts.Total > 0)
                logger.LogDebug(
                    "The watcher of data source '{DataSourceId}' reported {FurtherChanges} further file system change(s) within {Seconds} s: {Relevant} concern the RAG index, {Ignored} do not. The last one was at '{Path}'.",
                    dataSourceId,
                    counts.Total,
                    WATCHER_SUMMARY_SECONDS,
                    counts.Relevant,
                    counts.Ignored,
                    counts.LastPath);
        }).Observe($"{nameof(FileSourceIndexer)}: summarizing the file system changes of a data source");
    }

    private void ScheduleWatchedDataSourceRefresh(string dataSourceId)
    {
        if (!settingsManager.ConfigurationData.App.DataSourceIndexing.AutomaticRefresh)
            return;

        var debounceToken = new CancellationTokenSource();

        lock (this.watcherDebounceLock)
        {
            if (this.watcherDebounceTokens.Remove(dataSourceId, out var existingToken))
                existingToken.Cancel();

            this.watcherDebounceTokens[dataSourceId] = debounceToken;
        }

        _ = Task.Run(async () =>
        {
            try
            {
                await Task.Delay(TimeSpan.FromSeconds(WATCHER_DEBOUNCE_SECONDS), debounceToken.Token);
                if (!this.TryCompletePendingWatcherRefresh(dataSourceId, debounceToken))
                    return;

                if (this.trackedSources.TryGetValue(dataSourceId, out var dataSource))
                {
                    logger.LogInformation("Queueing data source '{DataSourceName}' ({DataSourceId}) after file system changes settled. The hash pipeline will reindex only changed files.", dataSource.Name, dataSource.Id);
                    await this.requestRunCallback(dataSource.Id, DataSourceEmbeddingRefreshMode.WATCHER_HASH_CHECK);
                }
            }
            catch (OperationCanceledException)
            {
            }
            catch (Exception exception)
            {
                logger.LogWarning(exception, "Failed to queue watched data source '{DataSourceId}' after a file system change.", dataSourceId);
            }
            finally
            {
                debounceToken.Dispose();
            }
        });
    }

    private void EnsureWatcher(string dataSourceId)
    {
        if (this.trackedSources.TryGetValue(dataSourceId, out var dataSource))
            this.EnsureWatcher(dataSource);
    }

    private void CancelPendingWatcherRefresh(string dataSourceId)
    {
        lock (this.watcherDebounceLock)
        {
            if (this.watcherDebounceTokens.Remove(dataSourceId, out var token))
                token.Cancel();
        }
    }

    private void CancelAllPendingWatcherRefreshes()
    {
        lock (this.watcherDebounceLock)
        {
            foreach (var token in this.watcherDebounceTokens.Values)
                token.Cancel();

            this.watcherDebounceTokens.Clear();
        }
    }

    private bool TryCompletePendingWatcherRefresh(string dataSourceId, CancellationTokenSource debounceToken)
    {
        lock (this.watcherDebounceLock)
        {
            if (!this.watcherDebounceTokens.TryGetValue(dataSourceId, out var currentToken) || !ReferenceEquals(currentToken, debounceToken))
                return false;

            this.watcherDebounceTokens.Remove(dataSourceId);
            return true;
        }
    }

    internal static bool IsRelevantWatcherEvent(DataSourceWatcherConfiguration configuration, FileSystemEventArgs args)
    {
        if (args is RenamedEventArgs renamedArgs)
        {
            return IsRelevantWatcherPath(configuration, renamedArgs.FullPath, args.ChangeType)
                   || IsRelevantWatcherPath(configuration, renamedArgs.OldFullPath, args.ChangeType);
        }

        return IsRelevantWatcherPath(configuration, args.FullPath, args.ChangeType);
    }

    internal static bool IsRelevantWatcherPath(DataSourceWatcherConfiguration configuration, string path, WatcherChangeTypes changeType)
    {
        if (string.IsNullOrWhiteSpace(path))
            return false;

        var fileName = Path.GetFileName(path);
        if (string.IsNullOrWhiteSpace(fileName))
            return true;

        if (configuration.TargetFileName is { } targetFileName)
            return string.Equals(fileName, targetFileName, PathTools.COMPARISON);

        //
        // Git renames .git/index.lock to .git/index with almost every command, and a build or
        // npm install writes thousands of files into bin, obj, or node_modules. None of them is
        // part of the data source, so none of them may start a run over the whole folder. Only a
        // data source which keeps its Git repositories on their branch listens for a few files of
        // Git, cf. GitBranchWatch:
        //
        var selection = configuration.Selection;
        if (selection.LeavesOut(configuration.RootPath, path))
            return false;

        //
        // A folder which appears may have been moved here with all its files, and the watcher
        // reports the folder only:
        //
        if (Directory.Exists(path))
            return true;

        //
        // The Batch Processing assistant writes the transcript of a media file next to it. When
        // the data source selects the media file itself, the transcript is no document of its
        // own, so writing it must not start a run either:
        //
        if (MediaSidecarTranscripts.IsCoveredArtifact(path, selection))
            return false;

        if (selection.Selects(path))
            return true;

        //
        // A new or changed file outside the selection changes nothing in the index. The summary of
        // files outside the selection catches up with the next run, whatever starts it.
        //
        if (changeType is not WatcherChangeTypes.Deleted and not WatcherChangeTypes.Renamed)
            return false;

        //
        // Once a path is gone, the watcher no longer tells whether it was a folder. A path
        // without an extension may have been one, with indexed files below it. A file whose
        // content a selector read may have been indexed as well:
        //
        return string.IsNullOrWhiteSpace(Path.GetExtension(path)) || selection.CouldHaveSelected(path);
    }

    private static DataSourceWatcherConfiguration? GetWatchConfiguration(IDataSourceBase dataSource) => dataSource switch
    {
        DataSourceLocalDirectory localDirectory when RelocatedFilePaths.IsLocalAbsolute(localDirectory.Path) && Directory.Exists(localDirectory.Path) => new DataSourceWatcherConfiguration(
            localDirectory.Path,
            localDirectory.IncludeSubdirectories,
            localDirectory.IncludeHiddenFilesAndFolders,
            FilePatterns: FileNamePatterns.Parse(localDirectory.EffectiveFilePatterns),
            ExcludePatterns: FileExclusions.Parse(localDirectory.EffectiveExcludePatterns)),
        DataSourceLocalFile localFile when RelocatedFilePaths.IsLocalAbsolute(localFile.FilePath) && File.Exists(localFile.FilePath) && !string.IsNullOrWhiteSpace(Path.GetDirectoryName(localFile.FilePath)) => new DataSourceWatcherConfiguration(
            Path.GetDirectoryName(localFile.FilePath)!,
            false,
            TargetFileName: Path.GetFileName(localFile.FilePath)),
        _ => null,
    };

    internal static bool IsSameWatchConfiguration(DataSourceWatcherConfiguration left, DataSourceWatcherConfiguration right)
    {
        return left.IncludeSubdirectories == right.IncludeSubdirectories
               && left.IncludeHiddenFilesAndFolders == right.IncludeHiddenFilesAndFolders
               && string.Equals(left.RootPath, right.RootPath, PathTools.COMPARISON)
               && string.Equals(left.TargetFileName, right.TargetFileName, PathTools.COMPARISON)
               && FileNamePatterns.AreEquivalent(left.FilePatterns, right.FilePatterns)
               && FileNamePatterns.AreEquivalent(left.ExcludePatterns, right.ExcludePatterns);
    }

    internal sealed record DataSourceWatcherConfiguration(
        string RootPath,
        bool IncludeSubdirectories,
        bool IncludeHiddenFilesAndFolders = false,
        string? TargetFileName = null,
        IReadOnlyList<string>? FilePatterns = null,
        IReadOnlyList<string>? ExcludePatterns = null)
    {
        /// <summary>
        /// The files of a folder data source, judged the way its runs judge them, cf. FolderFileSelection.
        /// </summary>
        /// <remarks>
        /// Built on every call, so that a copy made with "with" judges by its own values. The size
        /// limit plays no part: a file which grew beyond it has to leave the index during a run.
        /// </remarks>
        public FolderFileSelection Selection => new(this.FilePatterns ?? [], this.ExcludePatterns ?? [], this.IncludeSubdirectories, this.IncludeHiddenFilesAndFolders, int.MaxValue);
    }

    private sealed record DataSourceWatcherRegistration(FileSystemWatcher Watcher, DataSourceWatcherConfiguration Configuration);
}
