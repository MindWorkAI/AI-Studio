using AIStudio.Settings;
using AIStudio.Tools.Databases;
using AIStudio.Tools.Databases.ProvenanceStore;

using Microsoft.Extensions.Logging.Abstractions;

namespace AIStudio.Tests.Tools.Databases;

/// <summary>
/// Checks that a chat waits for the provenance store only so long and then carries on without it.
/// </summary>
[TestFixture]
public sealed class ProvenanceStoreAccessTests
{
    private static readonly TimeSpan SHORT = TimeSpan.FromMilliseconds(200);
    private static readonly TimeSpan LONG = TimeSpan.FromSeconds(20);

    [Test]
    public async Task AStoreWhichIsAvailableIsHandedOut()
    {
        await using var store = await TemporaryProvenanceStore.CreateAsync();

        Assert.That(await store.CreateClientProvider().TryGetProvenanceStoreAsync(), Is.SameAs(store.Client));
    }

    [Test]
    [NonParallelizable]
    public async Task AStoreWhichIsNotAvailableCountsAsNone()
    {
        // The data directory is static state of the whole application. Without one, the store cannot open:
        var previousDataDirectory = SettingsManager.DataDirectory;
        SettingsManager.DataDirectory = null;
        try
        {
            using var databases = new DatabaseClientProvider(null!, NullLoggerFactory.Instance);

            Assert.That(await databases.TryGetProvenanceStoreAsync(), Is.Null);
        }
        finally
        {
            SettingsManager.DataDirectory = previousDataDirectory;
        }
    }

    [Test]
    public async Task AStoreWhichNeverOpensIsGivenUpOn()
    {
        Assert.That(await TryOpenAsync(NeverOpenAsync, SHORT).WaitAsync(LONG), Is.Null);
    }

    [Test]
    public async Task AStoreWhichBlocksItsThreadIsGivenUpOn()
    {
        // SQLite does all its work on the calling thread, also in its async methods:
        var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var answered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        try
        {
            var opening = TryOpenAsync(_ =>
            {
                release.Task.Wait(LONG);
                answered.SetResult();
                return Task.FromResult<ProvenanceStoreClient>(new NoProvenanceStoreClient("SQLite", "A test."));
            }, SHORT);

            Assert.That(opening.IsCompleted, Is.False, "The caller got its thread back at once.");

            var store = await opening;
            using (Assert.EnterMultipleScope())
            {
                Assert.That(store, Is.Null);
                Assert.That(answered.Task.IsCompleted, Is.False, "The wait ended before the store answered.");
            }
        }
        finally
        {
            release.SetResult();
        }
    }

    [Test]
    public async Task AStoreWhichFailsCountsAsNone()
    {
        Assert.That(await TryOpenAsync(_ => throw new InvalidOperationException("A test."), LONG), Is.Null);
    }

    [Test]
    public void ACallerLearnsThatItsWaitWasCancelled()
    {
        using var cancellation = new CancellationTokenSource();
        var opening = TryOpenAsync(NeverOpenAsync, LONG, cancellation.Token);

        cancellation.Cancel();

        Assert.That(async () => await opening, Throws.InstanceOf<OperationCanceledException>());
    }

    [Test]
    public async Task AnAttemptGivenUpOnIsCancelled()
    {
        // Otherwise, it would keep its place in the queue for the store and hold up later attempts:
        var started = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var cancelled = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);

        Assert.That(await TryOpenAsync(token => WaitInTheQueueAsync(started, cancelled, token), SHORT), Is.Null);
        await cancelled.Task.WaitAsync(LONG);
    }

    [Test]
    public async Task AnAttemptIsCancelledTogetherWithItsCaller()
    {
        using var cancellation = new CancellationTokenSource();
        var started = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var cancelled = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var opening = TryOpenAsync(token => WaitInTheQueueAsync(started, cancelled, token), LONG, cancellation.Token);
        await started.Task.WaitAsync(LONG);

        // On this very thread, so that the wait ends before the attempt hears about the cancellation:
        // ReSharper disable once MethodHasAsyncOverload
        cancellation.Cancel();

        Assert.That(async () => await opening, Throws.InstanceOf<OperationCanceledException>());
        await cancelled.Task.WaitAsync(LONG);
    }

    private static Task<ProvenanceStoreClient?> TryOpenAsync(Func<CancellationToken, Task<ProvenanceStoreClient>> openStore, TimeSpan patience, CancellationToken token = default) => DatabaseClientProvider.TryOpenProvenanceStoreAsync(openStore, patience, NullLogger.Instance, token);

    /// <summary>
    /// Ignores the cancellation, as a database does which waits for a lock.
    /// </summary>
    private static Task<ProvenanceStoreClient> NeverOpenAsync(CancellationToken token) => new TaskCompletionSource<ProvenanceStoreClient>().Task;

    /// <summary>
    /// Waits like an attempt for which another one keeps the store busy, and notes when it is cancelled.
    /// </summary>
    private static async Task<ProvenanceStoreClient> WaitInTheQueueAsync(TaskCompletionSource started, TaskCompletionSource cancelled, CancellationToken token)
    {
        started.SetResult();
        try
        {
            await Task.Delay(Timeout.InfiniteTimeSpan, token);
        }
        catch (OperationCanceledException)
        {
            cancelled.SetResult();
            throw;
        }

        return new NoProvenanceStoreClient("SQLite", "A test.");
    }
}