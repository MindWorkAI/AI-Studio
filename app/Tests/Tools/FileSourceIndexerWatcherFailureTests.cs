using System.Collections.Concurrent;
using System.ComponentModel;
using System.Runtime.CompilerServices;

using AIStudio.Settings;
using AIStudio.Settings.DataModel;
using AIStudio.Tools.Services;
using AIStudio.Tools.Services.Indexing;

using Microsoft.Extensions.Logging.Abstractions;

namespace AIStudio.Tests.Tools;

/// <remarks>
/// On Windows, a folder which cannot be watched, such as a SharePoint site opened through WebDAV,
/// makes FileSystemWatcher raise its error from within EnableRaisingEvents. These tests do the same
/// with a start of their own, since no such folder exists where they run.
/// </remarks>
public sealed class FileSourceIndexerWatcherFailureTests
{
    private const string DATA_SOURCE_ID = "50e0f9ab-52a4-4b4f-9d5c-5f4f5f0c8a11";
    private const int ERROR_INVALID_FUNCTION = 1;

    private static readonly TimeSpan TIMEOUT = TimeSpan.FromSeconds(20);

    private string rootPath = string.Empty;

    [SetUp]
    public void CreateFolders()
    {
        this.rootPath = Path.Combine(Path.GetTempPath(), $"ai-studio-watcher-failure-{Guid.NewGuid():N}");
        Directory.CreateDirectory(Path.Combine(this.rootPath, "first"));
        Directory.CreateDirectory(Path.Combine(this.rootPath, "second"));
    }

    [TearDown]
    public void DeleteFolders() => Directory.Delete(this.rootPath, true);

    [Test]
    public void AFolderWhichRefusesItsFirstWatcherIsAskedOnlyOnce()
    {
        var starts = 0;
        using var indexer = CreateIndexer(watcher =>
        {
            starts++;
            RaiseError(watcher);
        });

        this.Track(indexer, "first");
        this.Track(indexer, "first");

        Assert.That(starts, Is.EqualTo(1), "Creating the next watcher from within the failure of the last one overflows the stack.");
    }

    [Test]
    public void AnotherFolderOfTheSameDataSourceGetsItsOwnAttempt()
    {
        var watchedPaths = new List<string>();
        using var indexer = CreateIndexer(watcher =>
        {
            watchedPaths.Add(watcher.Path);
            RaiseError(watcher);
        });

        this.Track(indexer, "first");
        this.Track(indexer, "second");

        Assert.That(watchedPaths, Is.EqualTo(new[] { this.GetFolder("first"), this.GetFolder("second") }));
    }

    [Test]
    public void ARefusedFolderIsAskedAgainOnceTrackingStartsAnew()
    {
        var starts = 0;
        using var indexer = CreateIndexer(watcher =>
        {
            starts++;
            RaiseError(watcher);
        });

        this.Track(indexer, "first");
        indexer.StopTrackingAll();
        this.Track(indexer, "first");

        Assert.That(starts, Is.EqualTo(2), "Switching the automatic refresh off and on is how the user asks for another attempt.");
    }

    [Test]
    public void AWatcherWhichFailsLaterWaitsForItsRetry()
    {
        var startedWatchers = new List<FileSystemWatcher>();
        using var indexer = CreateIndexer(startedWatchers.Add, _ => TimeSpan.FromHours(1));

        this.Track(indexer, "first");
        RaiseError(startedWatchers[0]);
        this.Track(indexer, "first");
        Assert.That(startedWatchers, Has.Count.EqualTo(1), "Queueing a data source refreshes the watchers, which must not get around the delay.");

        indexer.StopTracking(DATA_SOURCE_ID);
        this.Track(indexer, "first");
        Assert.That(startedWatchers, Has.Count.EqualTo(2), "Stopping the tracking drops the retry as well.");
    }

    [Test]
    public void TheFailureOfAStoppedWatcherChangesNothing()
    {
        var startedWatchers = new List<FileSystemWatcher>();
        var requestedDelays = new List<int>();
        using var indexer = CreateIndexer(startedWatchers.Add, failures =>
        {
            requestedDelays.Add(failures);
            return TimeSpan.FromHours(1);
        });

        this.Track(indexer, "first");
        indexer.StopTracking(DATA_SOURCE_ID);
        RaiseError(startedWatchers[0]);

        Assert.That(requestedDelays, Is.Empty);
    }

    [Test]
    public async Task AWatchedFolderIsRetriedUntilItCanBeWatchedAgainAndThenChecked()
    {
        var starts = 0;
        var requestedDelays = new ConcurrentQueue<int>();
        var requestedRuns = new ConcurrentQueue<string>();
        var recovered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var runRequested = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        FileSystemWatcher? firstWatcher = null;

        using var indexer = CreateIndexer(watcher =>
        {
            switch (Interlocked.Increment(ref starts))
            {
                case 1:
                    firstWatcher = watcher;
                    break;

                case 2 or 3:
                    RaiseError(watcher);
                    break;

                default:
                    recovered.TrySetResult();
                    break;
            }
        }, failures =>
        {
            requestedDelays.Enqueue(failures);
            return TimeSpan.FromMilliseconds(1);
        });

        this.Track(indexer, "first", (dataSourceId, _) =>
        {
            requestedRuns.Enqueue(dataSourceId);
            runRequested.TrySetResult();
            return Task.CompletedTask;
        });

        RaiseError(firstWatcher!);
        await recovered.Task.WaitAsync(TIMEOUT);
        await runRequested.Task.WaitAsync(TIMEOUT);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(requestedDelays, Is.EqualTo(new[] { 1, 2, 3 }), "Every failure in a row makes the next delay longer.");
            Assert.That(starts, Is.EqualTo(4));
            Assert.That(requestedRuns, Has.All.EqualTo(DATA_SOURCE_ID), "Nobody watched the folder meanwhile, so a run has to catch up.");
        }
    }

    [TestCase(1, 5)]
    [TestCase(2, 10)]
    [TestCase(3, 20)]
    [TestCase(7, 320)]
    [TestCase(8, 600)]
    [TestCase(int.MaxValue, 600)]
    public void TheRetryDelayGrowsUpToTenMinutes(int failures, int expectedSeconds)
    {
        Assert.That(FileSourceIndexer.GetWatcherRetryDelay(failures), Is.EqualTo(TimeSpan.FromSeconds(expectedSeconds)));
    }

    private static FileSourceIndexer CreateIndexer(Action<FileSystemWatcher> startWatcher, Func<int, TimeSpan>? retryDelay = null) =>
        new(new SettingsManager(NullLogger<SettingsManager>.Instance, null!), null!, null!, null!, NullLogger.Instance)
        {
            StartWatcher = startWatcher,
            WatcherRetryDelay = retryDelay ?? FileSourceIndexer.GetWatcherRetryDelay,
        };

    private static void RaiseError(FileSystemWatcher watcher) => OnError(watcher, new ErrorEventArgs(new Win32Exception(ERROR_INVALID_FUNCTION)));

    [UnsafeAccessor(UnsafeAccessorKind.Method)]
    private static extern void OnError(FileSystemWatcher watcher, ErrorEventArgs args);

    private string GetFolder(string name) => Path.Combine(this.rootPath, name);

    private void Track(FileSourceIndexer indexer, string folderName, Func<string, DataSourceEmbeddingRefreshMode, Task>? requestRun = null)
    {
        IIndexedDataSource dataSource = new DataSourceLocalDirectory
        {
            Id = DATA_SOURCE_ID,
            Name = "Deliverables",
            Type = DataSourceType.LOCAL_DIRECTORY,
            Path = this.GetFolder(folderName),
        };

        indexer.TrackChanges([dataSource], requestRun ?? ((_, _) => Task.CompletedTask));
    }
}