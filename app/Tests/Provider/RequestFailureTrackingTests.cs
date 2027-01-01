using System.Net;

using AIStudio.Provider;
using AIStudio.Settings;
using AIStudio.Tests.AIOperations;
using AIStudio.Tests.Tools.Web;

using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;

namespace AIStudio.Tests.Provider;

/// <summary>
/// Checks what a request tells its tracker when the provider keeps it waiting, turns it down, or falls silent.
/// </summary>
/// <remarks>
/// For a chat, most of these requests just end without an answer, after the user read why. Only the tracker lets a caller
/// tell them apart. The requests go to a real server on this computer, and the settings are reached through the static state
/// of the app, so these tests must not run in parallel.
/// </remarks>
[TestFixture]
[NonParallelizable]
public sealed class RequestFailureTrackingTests
{
    private static readonly TimeSpan LONGEST_WAIT = ProviderRetryPolicy.MAX_REQUESTED_WAIT * (1 + ProviderRetryPolicy.MAX_JITTER);

    /// <summary>
    /// How long a request may take which nobody has to wait for, in real time.
    /// </summary>
    private static readonly TimeSpan PATIENCE = TimeSpan.FromSeconds(30);

    private ManualClock clock = null!;
    private ModelRequestTracker tracker = null!;
    private ScriptedChatServer server = null!;
    private ServiceProvider serviceProvider = null!;
    private IServiceProvider previousServiceProvider = null!;

    [SetUp]
    public async Task PrepareAsync()
    {
        this.clock = new();
        this.tracker = new(this.clock);
        this.server = await ScriptedChatServer.StartAsync();
        this.previousServiceProvider = Program.SERVICE_PROVIDER;
        this.serviceProvider = new ServiceCollection().AddSingleton(new SettingsManager(NullLogger<SettingsManager>.Instance, null!)).BuildServiceProvider();
        Program.SERVICE_PROVIDER = this.serviceProvider;
    }

    [TearDown]
    public async Task RestoreApplicationStateAsync()
    {
        Program.SERVICE_PROVIDER = this.previousServiceProvider;
        await this.serviceProvider.DisposeAsync();
        await this.server.DisposeAsync();
    }

    [Test]
    public async Task EveryAttemptBeforeTheAnswerIsKept()
    {
        this.server.Fails(503, "Loading the model.");
        this.server.Fails(429, "Slow down.");
        this.server.Answers("Here I am.");

        this.tracker.Start();
        var request = this.CreateProvider().ReadStreamAsync(this.tracker);
        this.PassWait();
        this.PassWait();
        await request.WaitAsync(PATIENCE);
        var times = this.tracker.Stop();

        using (Assert.EnterMultipleScope())
        {
            Assert.That(this.tracker.FailedAttempts.Select(attempt => attempt.StatusCode), Is.EqualTo(new HttpStatusCode?[] { HttpStatusCode.ServiceUnavailable, HttpStatusCode.TooManyRequests }));
            Assert.That(this.tracker.FailedAttempts.Select(attempt => attempt.Wait), Is.All.InRange(TimeSpan.FromSeconds(1), LONGEST_WAIT));
            Assert.That(this.tracker.Failure, Is.Null);
            Assert.That(this.TimeOfFailedAttempts() + times.Prefill, Is.EqualTo(times.Total));
        }
    }

    [Test]
    public async Task TheLastAttemptIsNoneOfThem()
    {
        for (var attempt = 0; attempt < ProviderRetryPolicy.MAX_ATTEMPTS; attempt++)
            this.server.Fails(503, "All our computers are busy.");

        this.tracker.Start();
        var request = this.CreateProvider().ReadStreamAsync(this.tracker);
        for (var wait = 1; wait < ProviderRetryPolicy.MAX_ATTEMPTS; wait++)
            this.PassWait();

        await Assert.ThatAsync(() => request.WaitAsync(PATIENCE), Throws.TypeOf<ProviderRequestException>());
        var times = this.tracker.Stop();

        using (Assert.EnterMultipleScope())
        {
            Assert.That(this.tracker.FailedAttempts, Has.Count.EqualTo(ProviderRetryPolicy.MAX_ATTEMPTS - 1), "The exception says what became of the last one.");
            Assert.That(this.TimeOfFailedAttempts() + times.Prefill, Is.EqualTo(times.Total));
        }
    }

    [Test]
    public async Task AStopDuringTheWaitIsNoFailure()
    {
        this.server.Fails(503, "All our computers are busy.");
        using var stop = new CancellationTokenSource();

        this.tracker.Start();
        var request = this.CreateProvider().ReadStreamAsync(this.tracker, stop.Token);
        this.clock.WaitForTimer(LONGEST_WAIT);
        this.clock.Advance(TimeSpan.FromSeconds(1));
        await stop.CancelAsync();
        await request.WaitAsync(PATIENCE);
        var times = this.tracker.Stop();

        using (Assert.EnterMultipleScope())
        {
            Assert.That(this.tracker.Failure, Is.Null);
            Assert.That(this.tracker.FailedAttempts, Is.EqualTo(new ModelRequestFailedAttempt[] { new(HttpStatusCode.ServiceUnavailable, TimeSpan.Zero, TimeSpan.FromSeconds(1)) }));
            Assert.That(times, Is.EqualTo(new ModelRequestTimes(TimeSpan.FromSeconds(1), TimeSpan.Zero, null, null)));
        }
    }

    [TestCase(400)]
    [TestCase(401)]
    [TestCase(403)]
    [TestCase(404)]
    [TestCase(413)]
    [TestCase(422)]
    public async Task ARefusalNamesItsStatus(int statusCode)
    {
        this.server.Fails(statusCode, "No.");

        await this.AskAsync(this.CreateProvider());

        using (Assert.EnterMultipleScope())
        {
            Assert.That(this.tracker.Failure, Is.EqualTo(new ModelRequestFailure(ModelRequestFailureKind.PROVIDER_ERROR, (HttpStatusCode)statusCode)));
            Assert.That(this.tracker.FailedAttempts, Is.Empty);
        }
    }

    [Test]
    public async Task AServerWhichCannotBeReachedIsNoConnection()
    {
        var provider = this.CreateProvider();
        await this.server.DisposeAsync();

        await this.AskAsync(provider);

        Assert.That(this.tracker.Failure, Is.EqualTo(new ModelRequestFailure(ModelRequestFailureKind.NO_CONNECTION)));
    }

    [Test]
    public async Task AnAnswerWhichBreaksOffIsNamedAsSuch()
    {
        this.server.BreaksOff("Here I");

        await this.AskAsync(this.CreateProvider());

        Assert.That(this.tracker.Failure, Is.EqualTo(new ModelRequestFailure(ModelRequestFailureKind.STREAM_BROKE_OFF)));
    }

    [Test]
    public async Task AServerWhichTakesTooLongExceedsTheTimeLimit()
    {
        this.server.KeepsSilent();

        await this.AskAsync(new ScriptedServerProvider(this.server) { TimeLimit = TimeSpan.FromMilliseconds(200) });

        Assert.That(this.tracker.Failure, Is.EqualTo(new ModelRequestFailure(ModelRequestFailureKind.TIME_LIMIT)));
    }

    [Test]
    public async Task AWholeAnswerHasNoFailure()
    {
        this.server.Answers("Here I am.");

        await this.AskAsync(this.CreateProvider());

        using (Assert.EnterMultipleScope())
        {
            Assert.That(this.tracker.Failure, Is.Null);
            Assert.That(this.tracker.FailedAttempts, Is.Empty);
        }
    }

    private ScriptedServerProvider CreateProvider() => new(this.server) { Clock = this.clock };

    /// <summary>
    /// Sends a request which needs no wait.
    /// </summary>
    private async Task AskAsync(ScriptedServerProvider provider)
    {
        this.tracker.Start();
        await provider.ReadStreamAsync(this.tracker).WaitAsync(PATIENCE);
        this.tracker.Stop();
    }

    /// <summary>
    /// Lets the time pass until the request goes out again.
    /// </summary>
    private void PassWait()
    {
        this.clock.WaitForTimer(LONGEST_WAIT);
        this.clock.Advance(LONGEST_WAIT);
    }

    private TimeSpan TimeOfFailedAttempts() => this.tracker.FailedAttempts.Aggregate(TimeSpan.Zero, (sum, attempt) => sum + attempt.Duration + attempt.Wait);
}