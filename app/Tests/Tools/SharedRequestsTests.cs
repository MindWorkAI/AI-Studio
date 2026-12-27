using AIStudio.Tools;

namespace AIStudio.Tests.Tools;

/// <summary>
/// Checks who shares a request, and when it ends early.
/// </summary>
[TestFixture]
public sealed class SharedRequestsTests
{
    private static readonly TimeSpan PATIENCE = TimeSpan.FromSeconds(10);

    private SharedRequests<string, string> requests = null!;
    private int startedRequests;

    [SetUp]
    public void Prepare()
    {
        this.requests = new();
        this.startedRequests = 0;
    }

    [Test]
    public async Task WhoAsksMeanwhileSharesTheRequest()
    {
        var pending = new TaskCompletionSource<string>(TaskCreationOptions.RunContinuationsAsynchronously);
        var first = this.AskAsync("image", _ => pending.Task);
        var second = this.AskAsync("image", _ => pending.Task);
        var other = this.AskAsync("another image", _ => Task.FromResult("other"));

        pending.SetResult("same");
        var results = await Task.WhenAll(first, second, other).WaitAsync(PATIENCE);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(results, Is.EqualTo(new[] { "same", "same", "other" }));
            Assert.That(this.startedRequests, Is.EqualTo(2));
        }
    }

    [Test]
    public async Task WhoAsksLaterStartsAnotherRequest()
    {
        var first = await this.AskAsync("image", _ => Task.FromResult("first")).WaitAsync(PATIENCE);
        var second = await this.AskAsync("image", _ => Task.FromResult("second")).WaitAsync(PATIENCE);

        Assert.That(new[] { first, second }, Is.EqualTo(new[] { "first", "second" }), "Keeping results is up to a cache or a store.");
    }

    [Test]
    public async Task ACanceledCallerLeavesTheRequestToTheOthers()
    {
        var pending = new TaskCompletionSource<string>(TaskCreationOptions.RunContinuationsAsynchronously);
        using var cancellation = new CancellationTokenSource();
        var canceled = this.requests.RunAsync("image", Request, cancellation.Token);
        var waiting = this.requests.RunAsync("image", Request, CancellationToken.None);

        await cancellation.CancelAsync();
        Assert.That(async () => await canceled.WaitAsync(PATIENCE), Throws.InstanceOf<OperationCanceledException>());
        pending.SetResult("result");

        using (Assert.EnterMultipleScope())
        {
            Assert.That(await waiting.WaitAsync(PATIENCE), Is.EqualTo("result"));
            Assert.That(this.startedRequests, Is.EqualTo(1));
        }

        Task<string> Request(CancellationToken token)
        {
            Interlocked.Increment(ref this.startedRequests);
            return pending.Task.WaitAsync(token);
        }
    }

    [Test]
    public async Task ARequestNobodyWaitsForIsCanceled()
    {
        var started = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var stopped = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        using var cancellation = new CancellationTokenSource();
        var canceled = this.requests.RunAsync("image", async token =>
        {
            await using var registration = token.Register(stopped.SetResult);
            started.SetResult();
            await stopped.Task;
            token.ThrowIfCancellationRequested();
            return "never";
        }, cancellation.Token);

        await started.Task.WaitAsync(PATIENCE);
        await cancellation.CancelAsync();
        Assert.That(async () => await canceled.WaitAsync(PATIENCE), Throws.InstanceOf<OperationCanceledException>());
        await stopped.Task.WaitAsync(PATIENCE);

        var again = await this.AskAsync("image", _ => Task.FromResult("again")).WaitAsync(PATIENCE);
        Assert.That(again, Is.EqualTo("again"), "Nobody waits for a canceled request.");
    }

    [Test]
    public void AFailureReachesEverybodyWhoWaits()
    {
        var pending = new TaskCompletionSource<string>(TaskCreationOptions.RunContinuationsAsynchronously);
        var first = this.AskAsync("image", _ => pending.Task);
        var second = this.AskAsync("image", _ => pending.Task);

        pending.SetException(new InvalidOperationException("broken"));

        using (Assert.EnterMultipleScope())
        {
            Assert.That(async () => await first.WaitAsync(PATIENCE), Throws.InvalidOperationException.With.Message.EqualTo("broken"));
            Assert.That(async () => await second.WaitAsync(PATIENCE), Throws.InvalidOperationException.With.Message.EqualTo("broken"));
        }
    }

    private Task<string> AskAsync(string key, Func<CancellationToken, Task<string>> request) => this.requests.RunAsync(key, token =>
    {
        Interlocked.Increment(ref this.startedRequests);
        return request(token);
    }, CancellationToken.None);
}