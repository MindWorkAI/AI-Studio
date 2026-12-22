using AIStudio.Chat;
using AIStudio.Tools.Databases;
using AIStudio.Tools.Databases.ProvenanceStore;

namespace AIStudio.Tests.Chat;

/// <summary>
/// Checks that a chat waits for the provenance store only so long.
/// </summary>
[TestFixture]
public sealed class ChatProvenanceStoreAccessTests
{
    private static readonly TimeSpan SHORT = TimeSpan.FromMilliseconds(200);
    private static readonly TimeSpan LONG = TimeSpan.FromSeconds(20);

    [Test]
    public void AStoreWhichNeverOpensIsGivenUpOn()
    {
        Assert.That(async () => await ChatProvenance.OpenStoreAsync(NeverOpenAsync, SHORT, CancellationToken.None).WaitAsync(LONG), Throws.TypeOf<TimeoutException>());
    }

    [Test]
    public void AStoreWhichBlocksItsThreadIsGivenUpOn()
    {
        // SQLite does all its work on the calling thread, also in its async methods:
        using var release = new ManualResetEventSlim();
        try
        {
            var opening = ChatProvenance.OpenStoreAsync(_ =>
            {
                release.Wait(LONG);
                return Task.FromResult<ProvenanceStoreClient?>(Unavailable());
            }, SHORT, CancellationToken.None);

            Assert.That(opening.IsCompleted, Is.False, "The caller got its thread back at once.");
            Assert.That(async () => await opening, Throws.TypeOf<TimeoutException>());
            Assert.That(release.IsSet, Is.False, "The wait ended before the store did.");
        }
        finally
        {
            release.Set();
        }
    }

    [Test]
    public void ACancelledWaitEndsAtOnce()
    {
        using var cancellation = new CancellationTokenSource();
        var opening = ChatProvenance.OpenStoreAsync(NeverOpenAsync, LONG, cancellation.Token);

        cancellation.Cancel();

        Assert.That(async () => await opening, Throws.InstanceOf<OperationCanceledException>());
    }

    [Test]
    public async Task AnUnavailableStoreCountsAsNone()
    {
        Assert.That(await ChatProvenance.OpenStoreAsync(_ => Task.FromResult<ProvenanceStoreClient?>(Unavailable()), LONG, CancellationToken.None), Is.Null);
    }

    [Test]
    public async Task AnAttemptGivenUpOnIsCancelled()
    {
        // Otherwise, it would keep its place in the queue for the store and hold up later attempts:
        var cancelled = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var opening = ChatProvenance.OpenStoreAsync(async token =>
        {
            try
            {
                await Task.Delay(Timeout.InfiniteTimeSpan, token);
            }
            catch (OperationCanceledException)
            {
                cancelled.SetResult();
                throw;
            }

            return null;
        }, SHORT, CancellationToken.None);

        Assert.That(async () => await opening, Throws.TypeOf<TimeoutException>());
        await cancelled.Task.WaitAsync(LONG);
    }

    [Test]
    public async Task AChatCarriesOnWithoutAStoreWhichNeverOpens()
    {
        Assert.That(await ChatProvenance.TryOpenStoreAsync(NeverOpenAsync, SHORT, CancellationToken.None).WaitAsync(LONG), Is.Null);
    }

    [Test]
    public async Task AChatCarriesOnWithoutAStoreWhichFails()
    {
        Assert.That(await ChatProvenance.TryOpenStoreAsync(_ => throw new InvalidOperationException("A test."), LONG, CancellationToken.None), Is.Null);
    }

    [Test]
    public void AChatLearnsThatItsWaitWasCancelled()
    {
        using var cancellation = new CancellationTokenSource();
        var opening = ChatProvenance.TryOpenStoreAsync(NeverOpenAsync, LONG, cancellation.Token);

        cancellation.Cancel();

        Assert.That(async () => await opening, Throws.InstanceOf<OperationCanceledException>());
    }

    private static ProvenanceStoreClient Unavailable() => new NoProvenanceStoreClient("SQLite", "A test.", DatabaseClientStatus.UNAVAILABLE);

    /// <summary>
    /// Ignores the cancellation, as a database does which waits for a lock.
    /// </summary>
    private static Task<ProvenanceStoreClient?> NeverOpenAsync(CancellationToken token) => new TaskCompletionSource<ProvenanceStoreClient?>().Task;
}