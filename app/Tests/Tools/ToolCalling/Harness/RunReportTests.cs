using System.Net;

using AIStudio.Chat;
using AIStudio.Provider;
using AIStudio.Tests.Tools.Web;
using AIStudio.Tools.ToolCallingSystem;
using AIStudio.Tools.ToolCallingSystem.Harness;

using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace AIStudio.Tests.Tools.ToolCalling.Harness;

/// <summary>
/// Checks what the caller hears about the requests, the tool calls, and the end of a run, and that listening changes nothing.
/// </summary>
[TestFixture]
[NonParallelizable]
public sealed class RunReportTests : ToolCallingLoopTestBase
{
    private const string LONG_RESULT = "0123456789, and more of it.";

    private RecordingObserver observer = null!;
    private ManualClock clock = null!;
    private CancellationTokenSource stop = null!;

    /// <summary>
    /// The model of a test whose answer says more than its events carry.
    /// </summary>
    private ScriptedModel reportingModel = null!;

    private ToolCallingPolicy Policy => new() { Observer = this.observer };

    [SetUp]
    public void StartAnew()
    {
        this.observer = new();
        this.clock = new();
        this.stop = new();
    }

    [TearDown]
    public void DisposeStop() => this.stop.Dispose();

    [Test]
    public async Task EveryRequestAndEveryCallIsReportedWithItsTimesAndNumbers()
    {
        this.reportingModel = new(request => request.Number is 1 ? CallTheTool() : Answer());
        var tool = new TestTool(Definition(), execute: _ =>
        {
            this.Pass(40);
            return new() { TextContent = RESULT };
        });

        await this.RunAsync(this.reportingModel, this.Policy, OfferOf(tool), clock: this.clock);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(this.observer.Outcomes, Is.EqualTo(new[] { "request REQUESTED_TOOLS", "tool SUCCESS", "request ANSWERED", "run ANSWERED" }));
            Assert.That(this.observer.Requests, Is.EqualTo(new[]
            {
                new ToolCallingRequestReport(1, 1, false)
                {
                    Outcome = ToolCallingRequestOutcome.REQUESTED_TOOLS,
                    PromptTokens = 120,
                    OutputUsage = new(55, null),
                    Times = Times(7, 1, 2, 4),
                    ServerTimings = new(TimeSpan.Zero, TimeSpan.FromSeconds(1)),
                },
                new ToolCallingRequestReport(2, 1, false)
                {
                    Outcome = ToolCallingRequestOutcome.ANSWERED,
                    Times = Times(24, 8, null, 16),
                },
            }));
            Assert.That(this.observer.ToolCalls, Is.EqualTo(new[] { new ToolCallReport(1, "call-1", TOOL_ID, ToolInvocationTraceStatus.SUCCESS, TimeSpan.FromSeconds(40), RESULT.Length, null) }));
        }

        return;

        IEnumerable<ToolCallingStreamEvent> CallTheTool()
        {
            yield return ToolCallingStreamEvent.TextDelta(new ContentStreamChunk(string.Empty, [], TokenUsage.Of(120)));
            this.Pass(1);
            yield return ToolCallingStreamEvent.TextDelta(new ContentStreamChunk(string.Empty, []) { IsReasoning = true });
            this.Pass(2);
            this.reportingModel.Tracker.Write();
            this.Pass(4);

            // A server which knows nothing of the thinking says 0, although everybody saw it:
            this.reportingModel.Tracker.Report(new(55, 0), new(TimeSpan.Zero, TimeSpan.FromSeconds(1)));
            yield return Completed(string.Empty, Call());
        }

        IEnumerable<ToolCallingStreamEvent> Answer()
        {
            this.Pass(8);
            yield return Text(ANSWER);
            this.Pass(16);
            yield return Completed(ANSWER);
        }
    }

    [Test]
    public async Task ThinkingWithinTheTextCountsAsThinking()
    {
        await this.RunAsync(new ScriptedModel(_ => Think()), this.Policy, ToolOffer.EMPTY, clock: this.clock);

        Assert.That(this.observer.Requests.Single().Times, Is.EqualTo(Times(7, 1, 2, 4)));
        return;

        IEnumerable<ToolCallingStreamEvent> Think()
        {
            this.Pass(1);
            yield return Text("<think>Which city is meant?");
            this.Pass(2);
            yield return Text("</think>It rains.");
            this.Pass(4);
            yield return Completed("It rains.");
        }
    }

    [Test]
    public async Task ADiscardedAnswerIsARequestOfItsOwn()
    {
        var run = await this.RunAsync(new ScriptedModel([Text("Use"), Discarded()], [Discarded()]), this.Policy, ToolOffer.EMPTY);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(run.EndsWithoutAnswer, Is.True);
            Assert.That(this.observer.Requests.Select(report => $"{report.Round}.{report.Attempt}"), Is.EqualTo(new[] { "1.1", "1.2" }));
            Assert.That(this.observer.Outcomes, Is.EqualTo(new[] { "request DISCARDED", "request DISCARDED", "run WITHOUT_ANSWER" }));
        }
    }

    [Test]
    public async Task AnAnswerWhichEndedEarlySaysWhy()
    {
        await this.RunAsync(new ScriptedModel([Text("It"), EndedEarly()]), this.Policy, OfferOf(Tool()));
        var report = this.observer.Requests.Single();

        using (Assert.EnterMultipleScope())
        {
            Assert.That(this.observer.Outcomes, Is.EqualTo(new[] { "request ENDED_EARLY", "run ENDED_EARLY" }), "No call of such an answer runs.");
            Assert.That(report.EarlyEnd?.Reason, Is.EqualTo(EarlyAnswerEndReason.OUTPUT_LIMIT));
            Assert.That(report.EarlyEnd?.LeftOutToolCalls, Is.True);
        }
    }

    [Test]
    public async Task ARunWithoutAnAnswerSaysSo()
    {
        await this.RunAsync(new ScriptedModel([Completed(string.Empty, Call())], [Completed(string.Empty)]), this.Policy, OfferOf(Tool()));

        Assert.That(this.observer.Outcomes, Is.EqualTo(new[] { "request REQUESTED_TOOLS", "tool SUCCESS", "request EMPTY", "run WITHOUT_ANSWER" }));
    }

    [Test]
    public async Task TheLastRoundIsReportedAsSuch()
    {
        await this.RunAsync(CallingForever(), this.Policy with { MaxToolCalls = 1 }, OfferOf(Tool()));

        using (Assert.EnterMultipleScope())
        {
            Assert.That(this.observer.Requests.Select(report => report.IsLastRound), Is.EqualTo(new[] { false, true }));
            Assert.That(this.observer.Outcomes[^1], Is.EqualTo("run ANSWERED"));
        }
    }

    [Test]
    public async Task ACallWhichIsNoLongerAllowedLeavesTheAnswerEmpty()
    {
        await this.RunAsync(new ScriptedModel([Completed(string.Empty, Call())], [Completed(string.Empty, Call("call-2"))]), this.Policy with { MaxToolCalls = 1 }, OfferOf(Tool()));

        Assert.That(this.observer.Outcomes, Is.EqualTo(new[] { "request REQUESTED_TOOLS", "tool SUCCESS", "request EMPTY", "run WITHOUT_ANSWER" }));
    }

    [Test]
    public async Task AToolMayEndTheRun()
    {
        await this.RunAsync(CallingForever(), this.Policy with { EndingToolIds = new HashSet<string>(StringComparer.Ordinal) { TOOL_ID } }, OfferOf(Tool()));

        Assert.That(this.observer.Outcomes, Is.EqualTo(new[] { "request REQUESTED_TOOLS", "tool SUCCESS", "run ENDED_BY_TOOL" }));
    }

    [Test]
    public async Task TheCallerMayEndTheRun()
    {
        await this.RunAsync(CallingForever(), this.Policy with { BeforeRequestAsync = (_, _) => Task.FromResult(ToolCallingRequestDecision.STOP) }, OfferOf(Tool()));

        Assert.That(this.observer.Outcomes, Is.EqualTo(new[] { "run ENDED_BY_CALLER" }), "No request was sent.");
    }

    [Test]
    public async Task TheTimeTheCallerTakesBelongsToNoRequest()
    {
        var policy = this.Policy with
        {
            BeforeRequestAsync = (_, _) =>
            {
                this.Pass(600);
                return Task.FromResult(ToolCallingRequestDecision.CONTINUE);
            },
        };

        await this.RunAsync(new ScriptedModel([Text(ANSWER), Completed(ANSWER)]), policy, ToolOffer.EMPTY, clock: this.clock);

        Assert.That(this.observer.Requests.Single().Times.Total, Is.EqualTo(TimeSpan.Zero));
    }

    [Test]
    public async Task AnErrorOfTheCallerIsNoRequest()
    {
        var policy = this.Policy with { BeforeRequestAsync = (_, _) => throw new IOException("The disk is full.") };

        using (Assert.EnterMultipleScope())
        {
            await Assert.ThatAsync(() => this.RunAsync(CallingForever(), policy, OfferOf(Tool())), Throws.InstanceOf<IOException>());
            Assert.That(this.observer.Outcomes, Is.EqualTo(new[] { "run FAILED" }));
        }
    }

    [Test]
    public async Task ARequestWhichFailedInSilenceIsReported()
    {
        // The user was told already, so the stream ends without a word:
        await this.RunAsync(new ScriptedModel([Text("It ra")]), this.Policy, ToolOffer.EMPTY);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(this.observer.Outcomes, Is.EqualTo(new[] { "request FAILED", "run FAILED" }));
            Assert.That(this.observer.Requests.Single().Failure, Is.EqualTo(ModelRequestFailure.UNKNOWN));
        }
    }

    [Test]
    public async Task ARequestWhichThrowsSaysWhatTheProviderAnswered()
    {
        var model = new ScriptedModel(_ => throw new ProviderRequestException(ProviderRequestFailureReason.PROVIDER_UNAVAILABLE, "Try again later.", HttpStatusCode.ServiceUnavailable));

        using (Assert.EnterMultipleScope())
        {
            await Assert.ThatAsync(() => this.RunAsync(model, this.Policy, ToolOffer.EMPTY), Throws.InstanceOf<ProviderRequestException>(), "The caller still gets the exception.");
            Assert.That(this.observer.Outcomes, Is.EqualTo(new[] { "request FAILED", "run FAILED" }));
            Assert.That(this.observer.Requests.Single().Failure, Is.EqualTo(new ModelRequestFailure(ModelRequestFailureKind.PROVIDER_ERROR, HttpStatusCode.ServiceUnavailable, ProviderRequestFailureReason.PROVIDER_UNAVAILABLE)));
        }
    }

    [Test]
    public async Task AProviderWhichSaysNothingFailsTheRun()
    {
        using (Assert.EnterMultipleScope())
        {
            await Assert.ThatAsync(() => this.RunAsync(new ScriptedModel([Completed(string.Empty)]), this.Policy, ToolOffer.EMPTY), Throws.InstanceOf<ProviderRequestException>());
            Assert.That(this.observer.Outcomes, Is.EqualTo(new[] { "request EMPTY", "run FAILED" }), "The request itself went through.");
        }
    }

    [Test]
    public async Task AStopIsNoFailure()
    {
        await this.RunAsync(new ScriptedModel(_ => StopWhileWriting()), this.Policy, ToolOffer.EMPTY, token: this.stop.Token);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(this.observer.Outcomes, Is.EqualTo(new[] { "request STOPPED", "run STOPPED" }));
            Assert.That(this.observer.Requests.Single().Failure, Is.Null);
        }

        return;

        IEnumerable<ToolCallingStreamEvent> StopWhileWriting()
        {
            yield return Text("It ra");
            this.stop.Cancel();
            yield return Completed(ANSWER);
        }
    }

    [Test]
    public async Task AStopWhichThrowsIsNoFailureEither()
    {
        var model = new ScriptedModel(_ =>
        {
            this.stop.Cancel();
            throw new OperationCanceledException(this.stop.Token);
        });

        using (Assert.EnterMultipleScope())
        {
            await Assert.ThatAsync(() => this.RunAsync(model, this.Policy, ToolOffer.EMPTY, token: this.stop.Token), Throws.InstanceOf<OperationCanceledException>());
            Assert.That(this.observer.Outcomes, Is.EqualTo(new[] { "request STOPPED", "run STOPPED" }));
            Assert.That(this.observer.Requests.Single().Failure, Is.Null);
        }
    }

    [Test]
    public async Task AStopDuringAToolEndsTheRun()
    {
        var tool = new TestTool(Definition())
        {
            ExecuteSlowly = async token =>
            {
                await this.stop.CancelAsync();
                token.ThrowIfCancellationRequested();
                return new();
            },
        };

        using (Assert.EnterMultipleScope())
        {
            await Assert.ThatAsync(() => this.RunAsync(CallingForever(), this.Policy, OfferOf(tool), token: this.stop.Token), Throws.InstanceOf<OperationCanceledException>());
            Assert.That(this.observer.Outcomes, Is.EqualTo(new[] { "request REQUESTED_TOOLS", "run STOPPED" }));
        }
    }

    [Test]
    public async Task AReaderWhoGoesAwayEndsTheRun()
    {
        var context = new ToolCallingLoopContext
        {
            ChatThread = new() { RuntimeToolCallingPolicy = this.Policy },
            Offer = ToolOffer.EMPTY,
            ToolExecutor = this.CreateToolExecutor(),
            Provider = new NoProvider(),
            ProviderInstanceName = "Test provider",
            ProviderType = LLMProviders.NONE,
            ModelId = "test-model",
        };

        await foreach (var _ in new ToolCallingLoop(NullLogger<ToolCallingLoop>.Instance).RunAsync(new ScriptedModel([Text("It"), Text(" rains."), Completed("It rains.")]), context))
            break;

        Assert.That(this.observer.Outcomes, Is.EqualTo(new[] { "request STOPPED", "run STOPPED" }));
    }

    [Test]
    public async Task ACallWithoutAnIdEndsTheRunWithoutAnAnswer()
    {
        await this.RunAsync(new ScriptedModel([Completed(string.Empty, Call(string.Empty))]), this.Policy, OfferOf(Tool()));

        using (Assert.EnterMultipleScope())
        {
            Assert.That(this.observer.Outcomes, Is.EqualTo(new[] { "request REQUESTED_TOOLS", "tool ERROR", "run WITHOUT_ANSWER" }));
            Assert.That(this.observer.ToolCalls.Single().ResultCharacters, Is.Zero, "Only the user reads the error.");
        }
    }

    [Test]
    public async Task ACallWhichDidNotRunHasNoDuration()
    {
        var thread = new ChatThread { RuntimeAsksForToolApproval = false };
        var model = new ScriptedModel(
            [Completed(string.Empty, Call("declined"), Call("made-up", "no_such_tool"), new("unreadable", TOOL_ID, "{", false))],
            [Text(ANSWER), Completed(ANSWER)]);

        await this.RunAsync(model, this.Policy, OfferOf(Tool()), thread, approval: ToolApprovalPolicy.DEFAULT, clock: this.clock);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(this.observer.ToolCalls.Select(report => $"{report.CallId} {report.ToolId} {report.Status}"), Is.EqualTo(new[] { $"declined {TOOL_ID} DECLINED", "made-up no_such_tool BLOCKED", "unreadable  ERROR" }));
            Assert.That(this.observer.ToolCalls.Select(report => report.Duration), Is.All.Null);
            Assert.That(this.observer.ToolCalls.Select(report => report.ResultCharacters), Is.EqualTo(model.Results.Select(result => result.Content.Length)), "The model reads why it gets nothing.");
        }
    }

    [Test]
    public async Task AFailedCallHasADuration()
    {
        var tool = new TestTool(Definition(), execute: _ =>
        {
            this.Pass(3);
            throw new IOException("The disk is full.");
        });

        await this.RunAsync(new ScriptedModel([Completed(string.Empty, Call())], [Text(ANSWER), Completed(ANSWER)]), this.Policy, OfferOf(tool), clock: this.clock);
        var report = this.observer.ToolCalls.Single();

        using (Assert.EnterMultipleScope())
        {
            Assert.That(report.Status, Is.EqualTo(ToolInvocationTraceStatus.ERROR));
            Assert.That(report.Duration, Is.EqualTo(TimeSpan.FromSeconds(3)));
        }
    }

    [Test]
    public async Task TheTimeTheUserTakesToConfirmDoesNotCount()
    {
        var answer = new ContentText();
        answer.StreamingEvent = () =>
        {
            if (answer.PendingToolApproval is { IsAnswered: false } question)
            {
                this.Pass(600);
                question.Answer(ToolApprovalDecision.RUN);
            }

            return Task.CompletedTask;
        };

        var tool = new TestTool(Definition(), execute: _ =>
        {
            this.Pass(3);
            return new() { TextContent = RESULT };
        });

        await this.RunIntoAsync([], answer, new ScriptedModel([Completed(string.Empty, Call())], [Text(ANSWER), Completed(ANSWER)]), this.Policy, OfferOf(tool), new() { RuntimeAsksForToolApproval = true }, approval: ToolApprovalPolicy.DEFAULT, clock: this.clock);

        Assert.That(this.observer.ToolCalls.Single().Duration, Is.EqualTo(TimeSpan.FromSeconds(3)));
    }

    [Test]
    public async Task AnOffloadedResultNamesWhereItIs()
    {
        var model = new ScriptedModel([Completed(string.Empty, Call())], [Text(ANSWER), Completed(ANSWER)]);
        await this.RunAsync(model, this.Policy with { ResultOffloader = new ScriptedOffloader(10) }, OfferOf(Tool(result: LONG_RESULT)));
        var report = this.observer.ToolCalls.Single();

        using (Assert.EnterMultipleScope())
        {
            Assert.That(report.OffloadId, Is.EqualTo(ScriptedOffloader.ID));
            Assert.That(report.ResultCharacters, Is.EqualTo(model.Results.Single().Content.Length), "What the model read, not what the tool returned.");
        }
    }

    [Test]
    public async Task AnObserverWhichFailsCostsNoAnswer()
    {
        var log = new LoopLog();
        var run = await this.RunAsync(new ScriptedModel([Completed(string.Empty, Call())], [Text(ANSWER), Completed(ANSWER)]), new() { Observer = new FailingObserver() }, OfferOf(Tool()), log: log);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(run.Text, Is.EqualTo(ANSWER));
            Assert.That(log.Entries.Where(entry => entry.Level is LogLevel.Error).Select(entry => entry.Exception), Has.Exactly(4).TypeOf<IOException>(), "Two requests, one call, and the end.");
        }
    }

    [Test]
    public Task ListeningToToolsChangesNothing() => this.ListeningChangesNothing(_ => new([Text("Let me see."), Completed("Let me see.", Call())], [Text(ANSWER), Completed(ANSWER)]));

    [Test]
    public Task ListeningUpToTheLimitChangesNothing() => this.ListeningChangesNothing(_ => CallingForever(callsPerRound: 4));

    [Test]
    public Task ListeningToADiscardedAnswerChangesNothing() => this.ListeningChangesNothing(_ => new([Text("Use"), Discarded()], [Text(ANSWER), Completed(ANSWER)]));

    [Test]
    public Task ListeningToAnEarlyEndChangesNothing() => this.ListeningChangesNothing(_ => new([Text("It"), EndedEarly()]));

    [Test]
    public Task ListeningToASilentFailureChangesNothing() => this.ListeningChangesNothing(_ => new([Completed(string.Empty, Call())], [Text("It ra")]));

    [Test]
    public Task ListeningToAnExceptionChangesNothing() => this.ListeningChangesNothing(_ => new([Completed(string.Empty)]));

    [Test]
    public Task ListeningToAStopChangesNothing() => this.ListeningChangesNothing(source => new(request => request.Number is 1 ? [Completed(string.Empty, Call())] : StopAfter(source, "It ra")));

    /// <summary>
    /// Has the same conversation twice, once without an observer and once with one.
    /// </summary>
    /// <param name="startConversation">Starts the conversation; the model gets the source which stops it.</param>
    private async Task ListeningChangesNothing(Func<CancellationTokenSource, ScriptedModel> startConversation)
    {
        var unheard = await this.DescribeAsync(startConversation, new());
        var heard = await this.DescribeAsync(startConversation, this.Policy);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(heard, Is.EqualTo(unheard));
            Assert.That(this.observer.Outcomes, Is.Not.Empty);
        }
    }

    private static IEnumerable<ToolCallingStreamEvent> StopAfter(CancellationTokenSource stop, string text)
    {
        yield return Text(text);
        stop.Cancel();
        yield return Completed(text);
    }

    /// <summary>
    /// Everything a conversation sends, shows, and throws, as lines which can be compared.
    /// </summary>
    private async Task<List<string>> DescribeAsync(Func<CancellationTokenSource, ScriptedModel> startConversation, ToolCallingPolicy policy)
    {
        using var ownStop = new CancellationTokenSource();
        var model = startConversation(ownStop);
        var chunks = new List<ContentStreamChunk>();
        var answer = new ContentText();
        var lines = new List<string>();
        try
        {
            await this.RunIntoAsync(chunks, answer, model, policy, OfferOf(Tool()), token: ownStop.Token);
        }
        catch (Exception exception)
        {
            lines.Add($"{exception.GetType().Name}: {exception.Message}");
        }

        lines.AddRange(chunks.Select(chunk => $"chunk '{chunk.Content}' {chunk.Sources.Count} {chunk.Passages.Count} {chunk.Usage} {chunk.IsReasoning} {chunk.EndsWithoutAnswer} {chunk.CharactersTakenBack} {chunk.EarlyEnd}"));
        lines.AddRange(model.Requests.Select(request => request.ToString()));
        lines.AddRange(model.Results.Select(result => result.ToString()));
        lines.AddRange(answer.ToolInvocations.Select(trace => $"{trace.ToolCallId} {trace.Status} {trace.Result}"));
        return lines;
    }

    private static ToolCallingStreamEvent EndedEarly() => ToolCallingStreamEvent.RoundCompleted(new ToolCallingRound("It", [Call()], []) { EarlyEnd = EarlyAnswerEnd.Of(EarlyAnswerEndReason.OUTPUT_LIMIT, "max_tokens") });

    private void Pass(int seconds) => this.clock.Advance(TimeSpan.FromSeconds(seconds));

    private static ModelRequestTimes Times(int total, int prefill, int? thinking, int? writing) => new(
        TimeSpan.FromSeconds(total),
        TimeSpan.FromSeconds(prefill),
        thinking is null ? null : TimeSpan.FromSeconds(thinking.Value),
        writing is null ? null : TimeSpan.FromSeconds(writing.Value));

    /// <summary>
    /// Keeps what the loop logs.
    /// </summary>
    private sealed class LoopLog : LogRecorder, ILogger<ToolCallingLoop>;

    /// <summary>
    /// An observer which takes no report.
    /// </summary>
    private sealed class FailingObserver : IToolCallingObserver
    {
        public Task OnRequestEndedAsync(ToolCallingRequestReport report) => throw new IOException("The disk is full.");

        public Task OnToolCallEndedAsync(ToolCallReport report) => Task.FromException(new IOException("The disk is full."));

        public Task OnRunEndedAsync(ToolCallingRunOutcome outcome) => throw new IOException("The disk is full.");
    }
}