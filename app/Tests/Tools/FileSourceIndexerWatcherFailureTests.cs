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
    public async Task AWatchedFolderIsRetriedUntilItCanBeWatchedAgain()
    {
        var starts = 0;
        var requestedDelays = new ConcurrentQueue<int>();
        var recovered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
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

        this.Track(indexer, "first");
        RaiseError(firstWatcher!);
        await recovered.Task.WaitAsync(TIMEOUT);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(requestedDelays, Is.EqualTo(new[] { 1, 2, 3 }), "Every failure in a row makes the next delay longer.");
            Assert.That(starts, Is.EqualTo(4));
        }
    }

    [Test]
    public async Task ARunCatchesUpOnceTheFolderIsWatchedAgain()
    {
        var starts = 0;
        var runs = 0;
        var runAfterFailure = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var runAfterRecovery = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        FileSystemWatcher? firstWatcher = null;

        //
        // The failure asks for a run as well. The folder stays out of reach until that run was
        // requested, so that the second one can only come from the recovery:
        //
        using var indexer = CreateIndexer(watcher =>
        {
            if (Interlocked.Increment(ref starts) is 1)
                firstWatcher = watcher;
            else if (!runAfterFailure.Task.IsCompleted)
                RaiseError(watcher);
        }, _ => TimeSpan.FromMilliseconds(50));

        this.Track(indexer, "first", (_, _) =>
        {
            if (Interlocked.Increment(ref runs) is 1)
                runAfterFailure.TrySetResult();
            else
                runAfterRecovery.TrySetResult();

            return Task.CompletedTask;
        });

        RaiseError(firstWatcher!);
        await runAfterFailure.Task.WaitAsync(TIMEOUT);
        Assert.That(async () => await runAfterRecovery.Task.WaitAsync(TIMEOUT), Throws.Nothing, "Nobody watched the folder meanwhile, so a run has to catch up.");
    }

    [Test]
    public async Task AFolderWatchedBeforeIsRetriedWhoeverStartsItsNextWatcher()
    {
        var starts = 0;
        var isQueuedMeanwhile = false;
        var recovered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        FileSystemWatcher? firstWatcher = null;
        FileSourceIndexer? trackedIndexer = null;

        using var indexer = CreateIndexer(watcher =>
        {
            switch (Interlocked.Increment(ref starts))
            {
                case 1:
                    firstWatcher = watcher;
                    break;

                case 2:
                    RaiseError(watcher);
                    break;

                default:
                    recovered.TrySetResult();
                    break;
            }
        }, _ =>
        {
            // The failed watcher is gone and its retry does not wait yet. A data source which is
            // queued right now refreshes the watchers and starts the next one on its own:
            if (!isQueuedMeanwhile)
            {
                isQueuedMeanwhile = true;
                this.Track(trackedIndexer!, "first");
            }

            return TimeSpan.FromMilliseconds(1);
        });

        trackedIndexer = indexer;
        this.Track(indexer, "first");
        RaiseError(firstWatcher!);

        Assert.That(async () => await recovered.Task.WaitAsync(TIMEOUT), Throws.Nothing, "The folder was watched before, so it can be watched again.");
    }

    [TestCase(false)]
    [TestCase(true)]
    public async Task AWatcherWhichLostChangesStaysAndARunFindsThem(bool isStillStarting)
    {
        var startedWatchers = new List<FileSystemWatcher>();
        var requestedDelays = new List<int>();
        var runRequested = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        using var indexer = CreateIndexer(watcher =>
        {
            startedWatchers.Add(watcher);
            if (isStillStarting)
                RaiseOverflow(watcher);
        }, failures =>
        {
            requestedDelays.Add(failures);
            return TimeSpan.FromHours(1);
        });

        this.Track(indexer, "first", (_, _) =>
        {
            runRequested.TrySetResult();
            return Task.CompletedTask;
        });

        if (!isStillStarting)
            RaiseOverflow(startedWatchers[0]);

        await runRequested.Task.WaitAsync(TIMEOUT);
        Assert.That(requestedDelays, Is.Empty, "The watcher goes on working, so nothing has to replace it.");

        RaiseError(startedWatchers[0]);
        Assert.That(requestedDelays, Is.EqualTo(new[] { 1 }), "Only the watcher which is still in use gets a retry.");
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

    private static void RaiseOverflow(FileSystemWatcher watcher) => OnError(watcher, new ErrorEventArgs(new InternalBufferOverflowException()));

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