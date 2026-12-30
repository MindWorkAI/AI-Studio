using System.Collections.Concurrent;
using System.ComponentModel;
using System.Runtime.CompilerServices;

using AIStudio.Settings;
using AIStudio.Settings.DataModel;
using AIStudio.Tools.Git;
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
    public void OnlyAFolderWhichRefusedItsFirstWatcherCannotBeWatchedUntilItIsAskedAgain()
    {
        var startedWatchers = new List<FileSystemWatcher>();
        using var indexer = CreateIndexer(watcher =>
        {
            startedWatchers.Add(watcher);
            if (watcher.Path == this.GetFolder("second"))
                RaiseError(watcher);
        }, _ => TimeSpan.FromHours(1));

        this.Track(indexer, "first");
        RaiseError(startedWatchers[0]);
        Assert.That(indexer.CannotWatch(DATA_SOURCE_ID), Is.False, "A folder which was watched before is only out of reach for now, and its retries go on.");

        this.Track(indexer, "second");
        Assert.That(indexer.CannotWatch(DATA_SOURCE_ID), Is.True);

        indexer.StopTracking(DATA_SOURCE_ID);
        Assert.That(indexer.CannotWatch(DATA_SOURCE_ID), Is.False, "A refresh which the user asks for stops the tracking of such a folder.");

        this.Track(indexer, "second");
        using (Assert.EnterMultipleScope())
        {
            Assert.That(startedWatchers.Count(watcher => watcher.Path == this.GetFolder("second")), Is.EqualTo(2), "The refresh asks the folder again, e.g., once the VPN is connected.");
            Assert.That(indexer.CannotWatch(DATA_SOURCE_ID), Is.True);
        }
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

        // The retry delay below needs the indexer, which exists only once CreateIndexer returned:
        var trackedIndexer = new StrongBox<FileSourceIndexer>();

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
                this.Track(trackedIndexer.Value!, "first");
            }

            return TimeSpan.FromMilliseconds(1);
        });

        trackedIndexer.Value = indexer;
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

    [Test]
    public void AGitFolderWhichRefusesItsWatcherIsLeftOutAndAskedOnlyOnce()
    {
        var workTree = this.CreateWorkTree("repository");
        var refusedWatchers = new List<FileSystemWatcher>();
        using var indexer = CreateIndexer(watcher =>
        {
            if (watcher.Path == this.GetFolder("first"))
                return;

            refusedWatchers.Add(watcher);
            RaiseError(watcher);
        });

        this.Track(indexer, "first");
        indexer.WatchGitBranches(DATA_SOURCE_ID, [workTree]);
        indexer.WatchGitBranches(DATA_SOURCE_ID, [workTree]);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(refusedWatchers, Has.Count.EqualTo(1), "Every run reports its Git folders, and asking the same folder again changes nothing.");
            Assert.That(() => refusedWatchers[0].EnableRaisingEvents = true, Throws.TypeOf<ObjectDisposedException>(), "A watcher which refused is not kept.");
            Assert.That(indexer.GetWatchedGitDirectories(DATA_SOURCE_ID), Is.EqualTo(new[] { workTree.GitDirectory }), "The folder stays listed, so that the next run does not ask it again.");
        }
    }

    [Test]
    public async Task AGitFolderWatcherWhichLostChangesStaysAndARunFindsThem()
    {
        var workTree = this.CreateWorkTree("repository");
        var gitWatchers = new List<FileSystemWatcher>();
        var runRequested = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        using var indexer = CreateIndexer(watcher =>
        {
            if (watcher.Path != this.GetFolder("first"))
                gitWatchers.Add(watcher);
        });

        this.Track(indexer, "first", (_, _) =>
        {
            runRequested.TrySetResult();
            return Task.CompletedTask;
        });

        indexer.WatchGitBranches(DATA_SOURCE_ID, [workTree]);
        RaiseOverflow(gitWatchers.Single());
        await runRequested.Task.WaitAsync(TIMEOUT);
        Assert.That(indexer.GetWatchedGitDirectories(DATA_SOURCE_ID), Is.EqualTo(new[] { workTree.GitDirectory }), "The watcher goes on working, so nothing has to replace it.");

        RaiseError(gitWatchers.Single());
        Assert.That(indexer.GetWatchedGitDirectories(DATA_SOURCE_ID), Is.Empty, "A watcher which failed while it worked is created anew by the next run.");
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

    /// <summary>
    /// Raises the error of a watcher the way the file system does, through the protected FileSystemWatcher.OnError.
    /// </summary>
    /// <remarks>
    /// Only the file system makes a watcher raise its error, and no folder on a machine which runs
    /// these tests refuses to be watched. OnError is documented, protected API of .NET. The accessor is no
    /// reflection: the runtime binds it to OnError once, like a direct call, without looking members up
    /// while the test runs. Only the tests use it, never the app.
    /// </remarks>
    [UnsafeAccessor(UnsafeAccessorKind.Method)]
    private static extern void OnError(FileSystemWatcher watcher, ErrorEventArgs args);

    private string GetFolder(string name) => Path.Combine(this.rootPath, name);

    /// <summary>
    /// Creates a Git work tree outside the folders of the data source, whose Git folder needs a watcher of its own.
    /// </summary>
    private GitWorkTreeState CreateWorkTree(string name)
    {
        var gitDirectory = Path.Combine(this.GetFolder(name), ".git");
        Directory.CreateDirectory(gitDirectory);
        return new GitWorkTreeState(this.GetFolder(name), gitDirectory, "main", false);
    }

    private void Track(FileSourceIndexer indexer, string folderName, Func<string, DataSourceEmbeddingRefreshMode, Task>? requestRun = null)
    {
        IIndexedDataSource dataSource = new DataSourceLocalDirectory
        {
            Id = DATA_SOURCE_ID,
            Name = "Deliverables",
            Type = DataSourceType.LOCAL_DIRECTORY,
            Path = this.GetFolder(folderName),
        };

        indexer.TrackChanges([dataSource], requestRun ?? ((_, _) => Task.CompletedTask), (_, _) => { });
    }
}