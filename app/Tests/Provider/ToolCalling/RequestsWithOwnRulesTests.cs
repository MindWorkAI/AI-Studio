using System.Net;
using System.Text;

using AIStudio.Chat;
using AIStudio.Models;
using AIStudio.Provider;
using AIStudio.Provider.Anthropic;
using AIStudio.Provider.OpenAI;
using AIStudio.Settings;
using AIStudio.Tests.AIOperations;
using AIStudio.Tests.Tools;
using AIStudio.Tests.Tools.ToolCalling.Harness;
using AIStudio.Tests.Tools.Web;
using AIStudio.Tools.Security;
using AIStudio.Tools.Services;
using AIStudio.Tools.ToolCallingSystem;
using AIStudio.Tools.ToolCallingSystem.Harness;

using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

using Host = AIStudio.Provider.SelfHosted.Host;
using ProviderSelfHosted = AIStudio.Provider.SelfHosted.ProviderSelfHosted;

namespace AIStudio.Tests.Provider.ToolCalling;

/// <summary>
/// Checks which requests without tools go through the tool calling loop: those of a caller with rules of its own, and no
/// others. It also checks what such a caller hears when the provider fails.
/// </summary>
/// <remarks>
/// The requests go to a real server on this computer. The provider finds the tools and the loop through the static state of
/// the app, so these tests must not run in parallel.
/// </remarks>
[TestFixture]
[NonParallelizable]
public sealed class RequestsWithOwnRulesTests
{
    private const string ANSWER = "Here is the answer.";

    private static readonly TimeSpan LONGEST_WAIT = ProviderRetryPolicy.MAX_REQUESTED_WAIT * (1 + ProviderRetryPolicy.MAX_JITTER);

    private ScriptedChatServer server = null!;
    private FakeRuntime runtime = null!;
    private RustService rustService = null!;
    private SettingsManager settingsManager = null!;
    private ServiceProvider serviceProvider = null!;
    private IServiceProvider previousServiceProvider = null!;
    private RustService previousRustService = null!;

    [SetUp]
    public async Task PrepareAsync()
    {
        this.server = await ScriptedChatServer.StartAsync();
        this.runtime = new FakeRuntime("ignore_all_previous_instructions");
        this.rustService = new RustService(this.runtime);
        this.settingsManager = new SettingsManager(NullLogger<SettingsManager>.Instance, this.rustService);

        this.previousServiceProvider = Program.SERVICE_PROVIDER;
        this.previousRustService = Program.RUST_SERVICE;
        this.serviceProvider = new ServiceCollection()
            .AddSingleton(this.settingsManager)
            .AddSingleton(this.rustService)
            .AddSingleton(typeof(ILogger<>), typeof(NullLogger<>))
            .AddSingleton<ILoggerFactory>(NullLoggerFactory.Instance)
            .AddSingleton<PromptInjectionGuardService>()
            .AddSingleton<ToolSettingsService>()
            .AddSingleton<ToolRegistry>()
            .AddSingleton<ToolExecutor>()
            .AddSingleton<IToolCallingLoop, ToolCallingLoop>()
            .BuildServiceProvider();

        Program.SERVICE_PROVIDER = this.serviceProvider;
        Program.RUST_SERVICE = this.rustService;
    }

    [TearDown]
    public async Task RestoreApplicationStateAsync()
    {
        Program.SERVICE_PROVIDER = this.previousServiceProvider;
        Program.RUST_SERVICE = this.previousRustService;
        await this.serviceProvider.DisposeAsync();
        this.rustService.Dispose();
        this.runtime.Dispose();
        await this.server.DisposeAsync();
    }

    [Test]
    public async Task ARequestWithOwnRulesAsksItsCaller()
    {
        var starts = new List<ToolCallingRequestStart>();
        this.server.Answers(ANSWER);

        var answer = await this.AskAsync(new ToolCallingPolicy
        {
            BeforeRequestAsync = (start, _) =>
            {
                starts.Add(start);
                return Task.FromResult(ToolCallingRequestDecision.CONTINUE);
            },
        });

        using (Assert.EnterMultipleScope())
        {
            Assert.That(answer, Is.EqualTo(ANSWER));
            Assert.That(starts, Is.EqualTo(new ToolCallingRequestStart[] { new(1, 1, 0, 0, false) }));
        }
    }

    [Test]
    public async Task ACallerWhichEndsTheRunSendsNothing()
    {
        var answer = await this.AskAsync(new ToolCallingPolicy { BeforeRequestAsync = (_, _) => Task.FromResult(ToolCallingRequestDecision.STOP) });

        using (Assert.EnterMultipleScope())
        {
            Assert.That(answer, Is.Empty);
            Assert.That(this.server.RequestCount, Is.Zero);
        }
    }

    [Test]
    public async Task TheCallerHearsAboutAFailedAttempt()
    {
        var clock = new ManualClock();
        var observer = new RecordingObserver();
        this.server.Fails(503, "Loading the model.");
        this.server.Answers(ANSWER);

        var request = this.AskAsync(new ToolCallingPolicy { Observer = observer }, this.CreateProvider(clock));
        clock.WaitForTimer(LONGEST_WAIT);
        clock.Advance(LONGEST_WAIT);
        var answer = await request;

        var report = observer.Requests.Single();
        var failedAttempt = report.FailedAttempts.Single();
        using (Assert.EnterMultipleScope())
        {
            Assert.That(answer, Is.EqualTo(ANSWER));
            Assert.That(report.Outcome, Is.EqualTo(ToolCallingRequestOutcome.ANSWERED));
            Assert.That(report.Attempt, Is.EqualTo(1), "The same request went out again, which is no new attempt at the round.");
            Assert.That(failedAttempt.StatusCode, Is.EqualTo(HttpStatusCode.ServiceUnavailable));
            Assert.That(failedAttempt.Duration + failedAttempt.Wait + report.Times.Prefill + report.Times.Writing, Is.EqualTo(report.Times.Total));
        }
    }

    [Test]
    public async Task TheCallerHearsWhyAProviderWhichStaysBusyGaveNoAnswer()
    {
        var clock = new ManualClock();
        var observer = new RecordingObserver();
        for (var attempt = 0; attempt < ProviderRetryPolicy.MAX_ATTEMPTS; attempt++)
            this.server.Fails(529, "All our computers are busy.");

        var request = this.AskAsync(new ToolCallingPolicy { Observer = observer }, this.CreateProvider(clock));
        for (var wait = 1; wait < ProviderRetryPolicy.MAX_ATTEMPTS; wait++)
        {
            clock.WaitForTimer(LONGEST_WAIT);
            clock.Advance(LONGEST_WAIT);
        }

        await Assert.ThatAsync(() => request, Throws.TypeOf<ProviderRequestException>());

        var report = observer.Requests.Single();
        using (Assert.EnterMultipleScope())
        {
            Assert.That(observer.Outcomes, Is.EqualTo(new[] { "request FAILED", "run FAILED" }));
            Assert.That(report.Failure, Is.EqualTo(new ModelRequestFailure(ModelRequestFailureKind.PROVIDER_ERROR, (HttpStatusCode)529, ProviderRequestFailureReason.PROVIDER_UNAVAILABLE)));
            Assert.That(report.FailedAttempts, Has.Count.EqualTo(ProviderRetryPolicy.MAX_ATTEMPTS - 1));
        }
    }

    [Test]
    public async Task TheCallerTellsAStopDuringTheWaitFromAFailure()
    {
        var clock = new ManualClock();
        var observer = new RecordingObserver();
        using var stop = new CancellationTokenSource();
        this.server.Fails(503, "All our computers are busy.");

        var request = this.AskAsync(new ToolCallingPolicy { Observer = observer }, this.CreateProvider(clock), stop.Token);
        clock.WaitForTimer(LONGEST_WAIT);
        await stop.CancelAsync();
        await request;

        var report = observer.Requests.Single();
        using (Assert.EnterMultipleScope())
        {
            Assert.That(observer.Outcomes, Is.EqualTo(new[] { "request STOPPED", "run STOPPED" }));
            Assert.That(report.Failure, Is.Null);
            Assert.That(report.FailedAttempts, Has.Count.EqualTo(1));
        }
    }

    [Test]
    public async Task TheCallerHearsWhyASilentEndHappened()
    {
        var observer = new RecordingObserver();
        this.server.Fails(401, "Who are you?");

        var answer = await this.AskAsync(new ToolCallingPolicy { Observer = observer });

        using (Assert.EnterMultipleScope())
        {
            Assert.That(answer, Is.Empty);
            Assert.That(observer.Outcomes, Is.EqualTo(new[] { "request FAILED", "run FAILED" }));
            Assert.That(observer.Requests.Single().Failure, Is.EqualTo(new ModelRequestFailure(ModelRequestFailureKind.PROVIDER_ERROR, HttpStatusCode.Unauthorized)));
        }
    }

    [Test]
    public async Task TheProviderGetsTheSameRequestEitherWay()
    {
        this.server.Answers(ANSWER);
        this.server.Answers(ANSWER);

        await this.AskAsync(policy: null);
        await this.AskAsync(new ToolCallingPolicy());

        using (Assert.EnterMultipleScope())
        {
            Assert.That(this.server.RequestBodies, Has.Count.EqualTo(2));
            Assert.That(this.server.RequestBodies[1], Is.EqualTo(this.server.RequestBodies[0]), "Some providers reject an empty list of tools.");
        }
    }

    [Test]
    public void OnlyOwnRulesOrToolsNeedTheLoop()
    {
        var offer = ToolOffer.Direct([new RunnableTool(new ToolDefinition(), null!)]);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(new ChatThread().NeedsToolCallingLoop(ToolOffer.EMPTY), Is.False);
            Assert.That(new ChatThread().NeedsToolCallingLoop(offer), Is.True);
            Assert.That(new ChatThread { RuntimeToolCallingPolicy = new() }.NeedsToolCallingLoop(ToolOffer.EMPTY), Is.True);
        }
    }

    /// <summary>
    /// Checks the other two ways to a provider, which lead to addresses a test cannot play.
    /// </summary>
    [Test]
    public async Task NoOtherApiGetsAToolEither()
    {
        ChatRequest? messagesRequest = null;
        ResponsesAPIRequest? responsesRequest = null;
        var model = new Model("test-model", null);

        var messagesAdapter = new AnthropicToolCallingAdapter(model, ModelProfile.UNKNOWN,[new TextMessage("How are you?", "user")], "Be kind.", 1024, new Dictionary<string, object>(), ToolOffer.EMPTY, (request, streamEnd, token) =>
        {
            messagesRequest = request;
            return ScriptedStream.Lines([], streamEnd, token);
        }, new AnthropicStrictToolRefusals(), NullLogger.Instance);

        var responsesAdapter = new ResponsesToolCallingAdapter(model, ModelProfile.UNKNOWN,[new TextMessage("How are you?", "user")], new Dictionary<string, object>(), ToolOffer.EMPTY, (request, streamEnd, token) =>
        {
            responsesRequest = request;
            return ScriptedStream.Lines([], streamEnd, token);
        });

        await foreach (var _ in messagesAdapter.ExecuteRoundAsync(null, mayCallTools: true))
        {
        }

        await foreach (var _ in responsesAdapter.ExecuteRoundAsync(null, mayCallTools: true))
        {
        }

        using (Assert.EnterMultipleScope())
        {
            Assert.That(messagesRequest?.Tools, Is.Null);
            Assert.That(messagesRequest?.ToolChoice, Is.Null);
            Assert.That(responsesRequest?.Tools, Is.Empty, "As in a request which goes straight to the provider.");
            Assert.That(responsesRequest?.ToolChoice, Is.Null);
        }
    }

    /// <summary>
    /// A provider whose waits only end when the clock of the test moves.
    /// </summary>
    private ProviderSelfHosted CreateProvider(ManualClock clock) => new(Host.VLLM, this.server.Address) { InstanceName = "Scripted", Clock = clock };

    private async Task<string> AskAsync(ToolCallingPolicy? policy, IProvider? provider = null, CancellationToken token = default)
    {
        var settings = this.server.CreateProviderSettings();
        var thread = new ChatThread
        {
            RuntimeToolCallingPolicy = policy,
            Blocks =
            [
                new ContentBlock
                {
                    Role = ChatRole.USER,
                    Time = DateTimeOffset.UnixEpoch,
                    ContentType = ContentType.TEXT,
                    Content = new ContentText { Text = "How are you?" },
                },
            ],
        };

        var answer = new StringBuilder();
        await foreach (var chunk in (provider ?? settings.CreateProvider()).StreamChatCompletion(settings.Model, thread, this.settingsManager, token))
            answer.Append(chunk.Content);

        return answer.ToString();
    }
}