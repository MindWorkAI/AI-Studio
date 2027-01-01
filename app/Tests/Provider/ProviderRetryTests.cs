using System.Net;

using AIStudio.Provider;
using AIStudio.Settings;
using AIStudio.Tests.AIOperations;
using AIStudio.Tests.Tools.Web;
using AIStudio.Tools.PluginSystem;

using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;

namespace AIStudio.Tests.Provider;

/// <summary>
/// Checks that a request waits for an overloaded provider, and what remains of it once it waits no longer.
/// </summary>
/// <remarks>
/// The requests go to a real server on this computer, while the clock only moves when a test says so: no test waits for
/// real. When a request goes out again is checked by ProviderRetryPolicyTests. The settings are reached through the static
/// state of the app, so these tests must not run in parallel.
/// </remarks>
[TestFixture]
[NonParallelizable]
public sealed class ProviderRetryTests
{
    private const string ANSWER = "Here I am again.";

    /// <summary>
    /// Long enough for every single wait, chance included.
    /// </summary>
    private static readonly TimeSpan LONGEST_WAIT = ProviderRetryPolicy.MAX_REQUESTED_WAIT * (1 + ProviderRetryPolicy.MAX_JITTER);

    /// <summary>
    /// How long a request may take which nobody has to wait for, in real time.
    /// </summary>
    private static readonly TimeSpan PATIENCE = TimeSpan.FromSeconds(30);

    private readonly string providerId = Guid.NewGuid().ToString();
    private readonly ManualClock clock = new();
    private ScriptedChatServer server = null!;
    private SettingsManager settingsManager = null!;
    private ServiceProvider serviceProvider = null!;
    private IServiceProvider previousServiceProvider = null!;

    [SetUp]
    public async Task PrepareAsync()
    {
        this.server = await ScriptedChatServer.StartAsync();
        this.settingsManager = new SettingsManager(NullLogger<SettingsManager>.Instance, null!);
        this.previousServiceProvider = Program.SERVICE_PROVIDER;
        this.serviceProvider = new ServiceCollection().AddSingleton(this.settingsManager).BuildServiceProvider();
        Program.SERVICE_PROVIDER = this.serviceProvider;
    }

    [TearDown]
    public async Task RestoreApplicationStateAsync()
    {
        Program.SERVICE_PROVIDER = this.previousServiceProvider;
        await this.serviceProvider.DisposeAsync();
        await this.server.DisposeAsync();
    }

    [TestCase(408)]
    [TestCase(429)]
    [TestCase(500)]
    [TestCase(502)]
    [TestCase(503)]
    [TestCase(529)]
    public async Task ABusyProviderIsAskedAgain(int statusCode)
    {
        this.server.Fails(statusCode, "Try again later.");
        this.server.Answers(ANSWER);

        var request = this.CreateProvider().AskAsync();
        this.PassWait();

        using (Assert.EnterMultipleScope())
        {
            Assert.That(await request, Is.EqualTo(ANSWER));
            Assert.That(this.server.RequestCount, Is.EqualTo(2));
        }
    }

    [TestCase(429, ProviderRequestFailureReason.TOO_MANY_REQUESTS)]
    [TestCase(500, ProviderRequestFailureReason.PROVIDER_UNAVAILABLE)]
    [TestCase(503, ProviderRequestFailureReason.PROVIDER_UNAVAILABLE)]
    public async Task AProviderWhichStaysBusyFailsRightAfterTheLastAttempt(int statusCode, ProviderRequestFailureReason reason)
    {
        for (var attempt = 0; attempt < ProviderRetryPolicy.MAX_ATTEMPTS; attempt++)
            this.server.Fails(statusCode, "All our computers are busy.");

        var request = this.CreateProvider().AskAsync();
        for (var wait = 1; wait < ProviderRetryPolicy.MAX_ATTEMPTS; wait++)
            this.PassWait();

        // Nobody moves the clock anymore, so a wait after the last attempt would never end:
        var failure = await CatchFailureAsync(request);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(this.server.RequestCount, Is.EqualTo(ProviderRetryPolicy.MAX_ATTEMPTS));
            Assert.That(failure.FailureReason, Is.EqualTo(reason));
            Assert.That(failure.StatusCode, Is.EqualTo((HttpStatusCode)statusCode));
            Assert.That(failure.ResponseBody, Does.Contain("All our computers are busy."));
            Assert.That(failure.UserMessage, Is.Not.Empty);
        }
    }

    [TestCase(500)]
    [TestCase(503)]
    [TestCase(529)]
    public async Task TheUserReadsWhatTheProviderSaid(int statusCode)
    {
        this.server.Fails(statusCode, "The model needs more memory than this server has.", new KeyValuePair<string, string>("x-should-retry", "false"));

        var failure = await this.AskAndFailAtOnceAsync();

        Assert.That(failure.UserMessage, Does.Contain("The model needs more memory than this server has."));
    }

    [Test]
    public async Task AProviderWhichSaysNothingIsNamedByItsStatus()
    {
        this.server.Fails(529, null, new KeyValuePair<string, string>("x-should-retry", "false"));

        Assert.That((await this.AskAndFailAtOnceAsync()).UserMessage, Does.Contain("529"));
    }

    [Test]
    public async Task AServerWhichCannotDoItIsAskedOnce()
    {
        this.server.Fails(501, "This model cannot chat.");

        var failure = await this.AskAndFailAtOnceAsync();

        using (Assert.EnterMultipleScope())
        {
            Assert.That(failure.FailureReason, Is.EqualTo(ProviderRequestFailureReason.PROVIDER_UNAVAILABLE));
            Assert.That(failure.UserMessage, Does.Contain("This model cannot chat."));
        }
    }

    [Test]
    public async Task WithoutCreditsNobodyWaits()
    {
        this.server.Fails(429, ScriptedServerProvider.OUT_OF_CREDITS, new KeyValuePair<string, string>("Retry-After", "20"));

        Assert.That((await this.AskAndFailAtOnceAsync()).FailureReason, Is.EqualTo(ProviderRequestFailureReason.INSUFFICIENT_QUOTA));
    }

    [Test]
    public async Task ATimeTooFarAheadIsNamedInsteadOfWaitedFor()
    {
        // The clock shows a full minute, so the half one has to count as a whole:
        this.server.Fails(429, "Slow down.", new KeyValuePair<string, string>("Retry-After", "3630"));
        var availableAt = this.clock.GetUtcNow().AddMinutes(61).ToLocalTime().ToString("g", I18N.I.Culture);

        var failure = await this.AskAndFailAtOnceAsync();

        using (Assert.EnterMultipleScope())
        {
            Assert.That(failure.FailureReason, Is.EqualTo(ProviderRequestFailureReason.TOO_MANY_REQUESTS));
            Assert.That(failure.UserMessage, Does.Contain(availableAt));
        }
    }

    [Test]
    public async Task TheProviderDecidesHowLongTheFirstWaitLasts()
    {
        this.server.Fails(503, "Loading the model.", new KeyValuePair<string, string>("Retry-After", "2"));
        this.server.Answers(ANSWER);

        var request = this.CreateProvider().AskAsync();
        this.clock.WaitForTimer(TimeSpan.FromSeconds(2.5));
        this.clock.Advance(TimeSpan.FromSeconds(1.9));
        Assert.That(this.server.RequestCount, Is.EqualTo(1), "Earlier than the provider asked for.");

        this.clock.Advance(TimeSpan.FromSeconds(0.6));
        Assert.That(await request, Is.EqualTo(ANSWER));
    }

    [Test]
    public async Task AStopEndsTheWait()
    {
        this.server.Fails(503, "All our computers are busy.");
        using var stop = new CancellationTokenSource();

        var request = this.CreateProvider().AskAsync(stop.Token);
        this.clock.WaitForTimer(LONGEST_WAIT);
        await stop.CancelAsync();

        using (Assert.EnterMultipleScope())
        {
            Assert.That(await request.WaitAsync(PATIENCE), Is.Empty);
            Assert.That(this.server.RequestCount, Is.EqualTo(1));
        }
    }

    [Test]
    public async Task AShortTimeLimitEndsWithTheReasonInsteadOfATimeout()
    {
        this.settingsManager.ConfigurationData.App.HttpClientTimeoutSeconds = 120;
        for (var attempt = 0; attempt < ProviderRetryPolicy.MAX_ATTEMPTS; attempt++)
            this.server.Fails(503, "All our computers are busy.");

        // 16 and 64 seconds fit into two minutes, whatever chance adds, and the next 90 do not:
        var request = this.CreateProvider().AskAsync();
        this.PassWait(TimeSpan.FromSeconds(20));
        this.PassWait(TimeSpan.FromSeconds(80));
        var failure = await CatchFailureAsync(request);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(this.server.RequestCount, Is.EqualTo(3));
            Assert.That(failure.StatusCode, Is.EqualTo(HttpStatusCode.ServiceUnavailable));
        }
    }

    [TestCase(429, "accepts no more requests")]
    [TestCase(500, "Out of memory.")]
    [TestCase(503, "overloaded")]
    [TestCase(529, "overloaded")]
    public async Task TheUserReadsWhyTheRequestWaitsUntilItGoesOn(int statusCode, string reason)
    {
        this.server.Fails(statusCode, "Out of memory.");
        this.server.Answers(ANSWER);
        using var notices = new WaitNoticeCollector(this.providerId);

        var request = this.CreateProvider().AskAsync();
        this.clock.WaitForTimer(LONGEST_WAIT);
        using (Assert.EnterMultipleScope())
        {
            Assert.That(notices.IsVisible, Is.True);
            Assert.That(notices.Shown.Single().Message, Does.Contain(reason));
        }

        this.clock.Advance(LONGEST_WAIT);
        await request;
        Assert.That(notices.IsVisible, Is.False);
    }

    [Test]
    public async Task TheNoticeDisappearsWithAStop()
    {
        this.server.Fails(503);
        using var notices = new WaitNoticeCollector(this.providerId);
        using var stop = new CancellationTokenSource();

        var request = this.CreateProvider().AskAsync(stop.Token);
        this.clock.WaitForTimer(LONGEST_WAIT);
        await stop.CancelAsync();
        await request.WaitAsync(PATIENCE);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(notices.Shown, Has.Count.EqualTo(1));
            Assert.That(notices.IsVisible, Is.False);
        }
    }

    [Test]
    public async Task TheNoticeDisappearsWhenTheRequestFailsForGood()
    {
        this.server.Fails(503);
        this.server.Fails(501);
        using var notices = new WaitNoticeCollector(this.providerId);

        var request = this.CreateProvider().AskAsync();
        this.PassWait();
        await CatchFailureAsync(request);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(notices.Shown, Has.Count.EqualTo(1));
            Assert.That(notices.IsVisible, Is.False);
        }
    }

    [Test]
    public async Task WhoDoesNotWaitReadsNoNotice()
    {
        this.server.Fails(501);
        using var notices = new WaitNoticeCollector(this.providerId);

        await this.AskAndFailAtOnceAsync();

        Assert.That(notices.Shown, Is.Empty);
    }

    private ScriptedServerProvider CreateProvider() => new(this.server) { Clock = this.clock, ConfiguredProviderId = this.providerId };

    /// <summary>
    /// Lets the time pass until the request goes out again.
    /// </summary>
    private void PassWait(TimeSpan? duration = null)
    {
        this.clock.WaitForTimer(duration ?? LONGEST_WAIT);
        this.clock.Advance(duration ?? LONGEST_WAIT);
    }

    /// <summary>
    /// Sends a request which has to fail after its first attempt, without any wait.
    /// </summary>
    private async Task<ProviderRequestException> AskAndFailAtOnceAsync()
    {
        var failure = await CatchFailureAsync(this.CreateProvider().AskAsync());
        Assert.That(this.server.RequestCount, Is.EqualTo(1));
        return failure;
    }

    private static async Task<ProviderRequestException> CatchFailureAsync(Task request) => (await Assert.ThrowsAsync<ProviderRequestException>(() => request.WaitAsync(PATIENCE)))!;
}