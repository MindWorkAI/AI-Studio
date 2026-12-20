using System.Collections.Concurrent;
using System.Diagnostics;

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

    /// <summary>
    /// How long a watcher has to work until its next failure counts as the first one again.
    /// </summary>
    private static readonly TimeSpan WATCHER_STABLE_AFTER = TimeSpan.FromMinutes(1);

    private static readonly TimeSpan WATCHER_FIRST_RETRY_DELAY = TimeSpan.FromSeconds(5);
    private static readonly TimeSpan WATCHER_MAX_RETRY_DELAY = TimeSpan.FromMinutes(10);

    private readonly WatcherChangeTally watcherChangeTally = new();
    private readonly ConcurrentDictionary<string, DataSourceWatcherRegistration> watchers = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>
    /// The data sources whose watcher failed while it worked, and which wait for a new one.
    /// </summary>
    private readonly ConcurrentDictionary<string, PendingWatcherRetry> pendingWatcherRetries = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>
    /// The data sources whose folder refused its first watcher, e.g., a SharePoint site opened through WebDAV.
    /// </summary>
    /// <remarks>
    /// The watchers are refreshed whenever a data source is queued. Without this memory, every one of
    /// these passes would ask the folder anew and log the same warning.
    /// </remarks>
    private readonly ConcurrentDictionary<string, DataSourceWatcherConfiguration> unwatchableSources = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>
    /// What was watched last of each data source since its tracking started, also while its watcher is gone.
    /// </summary>
    /// <remarks>
    /// Between the end of a watcher or of a wait and the next start, a data source which is queued may
    /// start the next watcher before its retry does. That start knows nothing about the failures
    /// before it, and only this memory tells it that the folder can be watched.
    /// </remarks>
    private readonly ConcurrentDictionary<string, DataSourceWatcherConfiguration> lastWatchedConfigurations = new(StringComparer.OrdinalIgnoreCase);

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

    /// <summary>
    /// Starts a watcher. Tests replace it to let a watcher fail the way the file system does.
    /// </summary>
    internal Action<FileSystemWatcher> StartWatcher { get; init; } = watcher => watcher.EnableRaisingEvents = true;

    /// <summary>
    /// How long to wait for a new watcher after the given number of failures in a row.
    /// </summary>
    internal Func<int, TimeSpan> WatcherRetryDelay { get; init; } = GetWatcherRetryDelay;

    /// <inheritdoc />
    public void TrackChanges(IReadOnlyCollection<IIndexedDataSource> dataSources, Func<string, DataSourceEmbeddingRefreshMode, Task> requestRun)
    {
        this.requestRunCallback = requestRun;

        var supportedSources = dataSources
            .Where(this.Supports)
            .ToDictionary(source => source.Id, StringComparer.OrdinalIgnoreCase);

        this.trackedSources = supportedSources;

        foreach (var existingWatcherId in this.GetKnownWatcherIds().Except(supportedSources.Keys, StringComparer.OrdinalIgnoreCase).ToList())
            this.StopTracking(existingWatcherId);

        foreach (var dataSource in supportedSources.Values)
            this.EnsureWatcher(dataSource);
    }

    /// <inheritdoc />
    public void StopTracking(string dataSourceId)
    {
        this.CancelPendingWatcherRefresh(dataSourceId);
        this.CancelPendingWatcherRetry(dataSourceId);
        this.unwatchableSources.TryRemove(dataSourceId, out _);
        this.lastWatchedConfigurations.TryRemove(dataSourceId, out _);

        if (this.watchers.TryRemove(dataSourceId, out var registration))
            registration.Watcher.Dispose();

        this.ForgetGitBranchWatch(dataSourceId);
    }

    /// <inheritdoc />
    public void StopTrackingAll()
    {
        foreach (var watcherId in this.GetKnownWatcherIds())
            this.StopTracking(watcherId);
    }

    /// <inheritdoc />
    public void Dispose()
    {
        this.CancelAllPendingWatcherRefreshes();

        foreach (var dataSourceId in this.pendingWatcherRetries.Keys.ToList())
            this.CancelPendingWatcherRetry(dataSourceId);

        foreach (var registration in this.watchers.Values)
            registration.Watcher.Dispose();

        this.watchers.Clear();
        this.ForgetAllGitBranchWatches();
    }

    private List<string> GetKnownWatcherIds() => this.watchers.Keys
        .Union(this.pendingWatcherRetries.Keys, StringComparer.OrdinalIgnoreCase)
        .Union(this.unwatchableSources.Keys, StringComparer.OrdinalIgnoreCase)
        .ToList();

    /// <summary>
    /// Watches a data source, unless it is watched already, waits for a new watcher, or cannot be watched at all.
    /// </summary>
    /// <param name="dataSource">The data source.</param>
    /// <param name="earlierFailures">How many watchers of this data source failed in a row before this one.</param>
    /// <returns>Whether the data source is watched now.</returns>
    private bool EnsureWatcher(IDataSourceBase dataSource, int earlierFailures = 0)
    {
        if (!settingsManager.ConfigurationData.App.DataSourceIndexing.AutomaticRefresh)
            return false;

        var configuration = GetWatchConfiguration(dataSource);
        if (configuration is null)
            return false;

        if (this.watchers.TryGetValue(dataSource.Id, out var existingRegistration))
        {
            if (IsSameWatchConfiguration(existingRegistration.Configuration, configuration))
                return true;

            this.StopTracking(dataSource.Id);
        }

        if (this.pendingWatcherRetries.TryGetValue(dataSource.Id, out var pendingRetry))
        {
            if (IsSameWatchConfiguration(pendingRetry.Configuration, configuration))
                return false;

            this.CancelPendingWatcherRetry(dataSource.Id);
        }

        if (this.unwatchableSources.TryGetValue(dataSource.Id, out var refusedConfiguration))
        {
            if (IsSameWatchConfiguration(refusedConfiguration, configuration))
                return false;

            this.unwatchableSources.TryRemove(dataSource.Id, out _);
        }

        return this.TryStartWatcher(dataSource.Id, configuration, earlierFailures);
    }

    private bool TryStartWatcher(string dataSourceId, DataSourceWatcherConfiguration configuration, int earlierFailures)
    {
        DataSourceWatcherRegistration? registration = null;
        try
        {
            registration = this.CreateWatcher(dataSourceId, configuration, earlierFailures);
            if (!this.watchers.TryAdd(dataSourceId, registration))
            {
                registration.Watcher.Dispose();
                return true;
            }

            this.StartWatcher(registration.Watcher);
        }
        catch (Exception exception)
        {
            logger.LogWarning(exception, "Failed to create file watcher for data source '{DataSourceId}' at '{RootPath}'.", dataSourceId, configuration.RootPath);
            if (registration is not null)
                this.RemoveWatcher(dataSourceId, registration);

            this.RetryWhenWatchedBefore(dataSourceId, configuration, earlierFailures);
            return false;
        }

        if (registration.CompleteStart() is not { } startFailure)
        {
            this.lastWatchedConfigurations[dataSourceId] = configuration;
            return true;
        }

        this.RemoveWatcher(dataSourceId, registration);

        //
        // A folder which was watched before is only out of reach for now, so its retries go on. One
        // which refuses its very first watcher cannot be watched, and asking again changes nothing:
        //
        if (earlierFailures > 0 || this.RetryWhenWatchedBefore(dataSourceId, configuration, earlierFailures))
        {
            logger.LogDebug(startFailure, "The folder '{RootPath}' of data source '{DataSourceId}' still cannot be watched.", configuration.RootPath, dataSourceId);
            return false;
        }

        this.unwatchableSources[dataSourceId] = configuration;
        logger.LogWarning(startFailure, "The folder '{RootPath}' of data source '{DataSourceId}' cannot be watched for changes. They are noticed only by the check at the next start or by a manual refresh.", configuration.RootPath, dataSourceId);
        return false;
    }

    /// <summary>
    /// Schedules a retry after a failed start which no retry made, provided the folder was watched before.
    /// </summary>
    /// <returns>Whether the folder was watched before and a retry is on its way.</returns>
    private bool RetryWhenWatchedBefore(string dataSourceId, DataSourceWatcherConfiguration configuration, int earlierFailures)
    {
        // A start by a retry needs no other one, since that retry goes on by itself:
        if (earlierFailures > 0)
            return false;

        if (!this.lastWatchedConfigurations.TryGetValue(dataSourceId, out var lastConfiguration) || !IsSameWatchConfiguration(lastConfiguration, configuration))
            return false;

        this.ScheduleWatcherRetry(dataSourceId, configuration, 1, this.WatcherRetryDelay(1));
        return true;
    }

    private DataSourceWatcherRegistration CreateWatcher(string dataSourceId, DataSourceWatcherConfiguration configuration, int earlierFailures)
    {
        var watcher = new FileSystemWatcher(configuration.RootPath)
        {
            // Filtering in managed code keeps rename events reliable: a native filter for one
            // file may suppress the event when that file is renamed to a different name.
            Filter = "*",
            IncludeSubdirectories = configuration.IncludeSubdirectories,
            NotifyFilter = NotifyFilters.FileName | NotifyFilters.DirectoryName | NotifyFilters.LastWrite | NotifyFilters.CreationTime | NotifyFilters.Size,
        };

        var registration = new DataSourceWatcherRegistration(watcher, configuration, earlierFailures);
        watcher.Changed += (_, args) => this.OnWatchedDataSourceChanged(dataSourceId, configuration, args);
        watcher.Deleted += (_, args) => this.OnWatchedDataSourceChanged(dataSourceId, configuration, args);
        watcher.Created += (_, args) => this.OnWatchedDataSourceChanged(dataSourceId, configuration, args);
        watcher.Renamed += (_, args) => this.OnWatchedDataSourceChanged(dataSourceId, configuration, args);
        watcher.Error += (_, args) =>
        {
            //
            // Too many changes at once, e.g., from a sync tool. The watcher lost some of them but goes
            // on working, whether it is still starting or not, so it is no failure of the folder:
            //
            if (args.GetException() is InternalBufferOverflowException overflow)
            {
                this.OnWatcherOverflowed(dataSourceId, registration, overflow);
                return;
            }

            //
            // .NET reports a folder which refuses to be watched from within the start of the watcher,
            // on the same stack. Creating the next watcher right here would nest one start into the
            // other until the stack overflows, which ends the whole process:
            //
            if (!registration.KeepStartFailure(args.GetException()))
                this.OnWatcherFailed(dataSourceId, registration, args.GetException());
        };

        return registration;
    }

    /// <summary>
    /// Lets a run find the changes which a working watcher lost.
    /// </summary>
    private void OnWatcherOverflowed(string dataSourceId, DataSourceWatcherRegistration registration, InternalBufferOverflowException exception)
    {
        // Somebody stopped or replaced this watcher already:
        if (!this.watchers.TryGetValue(dataSourceId, out var currentRegistration) || !ReferenceEquals(currentRegistration, registration))
            return;

        // Overflows arrive in bursts, like the changes which cause them:
        if (registration.IsOverflowLogDue())
            logger.LogWarning(exception, "The file watcher for data source '{DataSourceId}' lost some changes because too many arrived at once. A run will find them. Further losses within {Seconds} s are not logged.", dataSourceId, WATCHER_SUMMARY_SECONDS);

        this.ScheduleWatchedDataSourceRefresh(dataSourceId);
    }

    private void OnWatcherFailed(string dataSourceId, DataSourceWatcherRegistration registration, Exception exception)
    {
        // Somebody stopped or replaced this watcher already:
        if (!this.RemoveWatcher(dataSourceId, registration))
            return;

        var failures = registration.RunningTime >= WATCHER_STABLE_AFTER ? 1 : registration.EarlierFailures + 1;
        var delay = this.WatcherRetryDelay(failures);
        logger.LogWarning(exception, "The file watcher for data source '{DataSourceId}' failed. Recreating it in {Seconds} s.", dataSourceId, delay.TotalSeconds);

        this.ScheduleWatcherRetry(dataSourceId, registration.Configuration, failures, delay);
        this.ScheduleWatchedDataSourceRefresh(dataSourceId);
    }

    /// <summary>
    /// Waits, then watches the data source again. Goes on until that works or somebody stops it.
    /// </summary>
    private void ScheduleWatcherRetry(string dataSourceId, DataSourceWatcherConfiguration configuration, int failures, TimeSpan delay)
    {
        var retry = new PendingWatcherRetry(configuration);
        if (!this.pendingWatcherRetries.TryAdd(dataSourceId, retry))
            return;

        Task.Run(async () =>
        {
            try
            {
                await Task.Delay(delay, retry.Cancellation.Token);
            }
            catch (OperationCanceledException)
            {
                return;
            }

            // Whoever removes the retry decides what happens next:
            if (!this.pendingWatcherRetries.TryRemove(KeyValuePair.Create(dataSourceId, retry)))
                return;

            if (!this.trackedSources.TryGetValue(dataSourceId, out var dataSource))
                return;

            if (this.EnsureWatcher(dataSource, failures))
            {
                // Nobody watched the folder meanwhile, so a run has to find what changed:
                logger.LogInformation("The data source '{DataSourceId}' is watched again after {Failures} failure(s).", dataSourceId, failures);
                this.ScheduleWatchedDataSourceRefresh(dataSourceId);
                return;
            }

            if (settingsManager.ConfigurationData.App.DataSourceIndexing.AutomaticRefresh)
                this.ScheduleWatcherRetry(dataSourceId, configuration, failures + 1, this.WatcherRetryDelay(failures + 1));
        }).Observe($"{nameof(FileSourceIndexer)}: recreating the file watcher of a data source");
    }

    /// <summary>
    /// Doubles the delay with every failure in a row, up to a limit.
    /// </summary>
    /// <param name="failures">How many watchers of a data source failed in a row.</param>
    internal static TimeSpan GetWatcherRetryDelay(int failures)
    {
        // The exponent is limited as well, since the retries go on for as long as the app runs:
        var delay = WATCHER_FIRST_RETRY_DELAY * Math.Pow(2, Math.Clamp(failures - 1, 0, 10));
        return delay < WATCHER_MAX_RETRY_DELAY ? delay : WATCHER_MAX_RETRY_DELAY;
    }

    /// <returns>Whether the watcher was still the one of its data source.</returns>
    private bool RemoveWatcher(string dataSourceId, DataSourceWatcherRegistration registration)
    {
        var isRemoved = this.watchers.TryRemove(KeyValuePair.Create(dataSourceId, registration));
        registration.Watcher.Dispose();
        return isRemoved;
    }

    private void CancelPendingWatcherRetry(string dataSourceId)
    {
        if (this.pendingWatcherRetries.TryRemove(dataSourceId, out var retry))
            retry.Cancellation.Cancel();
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

    /// <summary>
    /// A watcher which is due to be created anew. A class, so that a retry is compared by reference and removes only itself.
    /// </summary>
    private sealed class PendingWatcherRetry(DataSourceWatcherConfiguration configuration)
    {
        public DataSourceWatcherConfiguration Configuration { get; } = configuration;

        /// <summary>
        /// Never disposed: it holds no timer, and a retry may end just while somebody cancels it.
        /// </summary>
        public CancellationTokenSource Cancellation { get; } = new();
    }

    /// <summary>
    /// A watcher, and whether it failed while it started. A class, so that a failure is compared by reference and removes only its own watcher.
    /// </summary>
    private sealed class DataSourceWatcherRegistration(FileSystemWatcher watcher, DataSourceWatcherConfiguration configuration, int earlierFailures)
    {
        private readonly Lock stateLock = new();
        private bool isStarted;
        private Exception? startFailure;
        private long startedTimestamp;
        private long? overflowLoggedTimestamp;

        public FileSystemWatcher Watcher { get; } = watcher;

        public DataSourceWatcherConfiguration Configuration { get; } = configuration;

        /// <summary>
        /// How many watchers of the data source failed in a row before this one.
        /// </summary>
        public int EarlierFailures { get; } = earlierFailures;

        /// <summary>
        /// How long the watcher has been working since its start was completed.
        /// </summary>
        public TimeSpan RunningTime => Stopwatch.GetElapsedTime(this.startedTimestamp);

        /// <summary>
        /// Keeps a failure for CompleteStart while the watcher is still starting.
        /// </summary>
        /// <returns>Whether the failure was kept. Otherwise, the watcher was working already.</returns>
        public bool KeepStartFailure(Exception exception)
        {
            lock (this.stateLock)
            {
                if (this.isStarted)
                    return false;

                this.startFailure ??= exception;
                return true;
            }
        }

        /// <summary>
        /// Ends the start of the watcher.
        /// </summary>
        /// <returns>The failure which was reported meanwhile, or null when the watcher works.</returns>
        public Exception? CompleteStart()
        {
            lock (this.stateLock)
            {
                this.isStarted = true;
                this.startedTimestamp = Stopwatch.GetTimestamp();
                return this.startFailure;
            }
        }

        /// <summary>
        /// Whether an overflow gets a line in the log. The first one does, and then at most one per WATCHER_SUMMARY_SECONDS.
        /// </summary>
        public bool IsOverflowLogDue()
        {
            lock (this.stateLock)
            {
                if (this.overflowLoggedTimestamp is { } lastTimestamp && Stopwatch.GetElapsedTime(lastTimestamp) < TimeSpan.FromSeconds(WATCHER_SUMMARY_SECONDS))
                    return false;

                this.overflowLoggedTimestamp = Stopwatch.GetTimestamp();
                return true;
            }
        }
    }
}
