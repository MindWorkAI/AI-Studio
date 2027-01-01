using AIStudio.Tools;
using AIStudio.Tools.ToolCallingSystem;
using AIStudio.Tools.ToolCallingSystem.Harness;

namespace AIStudio.Tests.Tools.ToolCalling.Harness;

/// <summary>
/// Checks how a caller has its say before each request of the tool calling loop.
/// </summary>
[TestFixture]
[NonParallelizable]
public sealed class BeforeRequestTests : ToolCallingLoopTestBase
{
    private const string NOTE = "Write a short note on how far you got.";

    private static readonly Source SOURCE = new("Handbook", "https://handbook.example.org/", SourceOrigin.TOOL);

    private readonly List<ToolCallingRequestStart> starts = [];
    private CancellationTokenSource stop = null!;

    [SetUp]
    public void StartAnew()
    {
        this.starts.Clear();
        this.stop = new();
    }

    [TearDown]
    public void DisposeStop() => this.stop.Dispose();

    [Test]
    public async Task TheCallerLearnsWhereTheRunStands()
    {
        await this.RunAsync(new ScriptedModel(
            [Completed(string.Empty, Call(), Call("call-2"))],
            [Completed(string.Empty, Call("call-3"))],
            [Text(ANSWER), Completed(ANSWER)]), this.PolicyWhichAnswers(_ => ToolCallingRequestDecision.CONTINUE), OfferOf(Tool()));

        Assert.That(this.starts, Is.EqualTo(new ToolCallingRequestStart[]
        {
            new(1, 1, 0, 0, false),
            new(2, 1, 2, RESULT.Length * 2, false),
            new(3, 1, 3, RESULT.Length * 3, false),
        }));
    }

    [Test]
    public async Task ASecondAttemptAsksAgain()
    {
        var run = await this.RunAsync(new ScriptedModel(
            [Discarded()],
            [Completed(string.Empty, Call())],
            [Discarded()],
            [Text(ANSWER), Completed(ANSWER)]), this.PolicyWhichAnswers(_ => ToolCallingRequestDecision.CONTINUE), OfferOf(Tool()));

        using (Assert.EnterMultipleScope())
        {
            Assert.That(this.starts.Select(start => $"{start.Round}.{start.Attempt}"), Is.EqualTo(new[] { "1.1", "1.2", "2.1", "2.2" }));
            Assert.That(run.Text, Is.EqualTo(ANSWER));
        }
    }

    [Test]
    public async Task TheCallerLearnsThatTheLimitIsReached()
    {
        await this.RunAsync(CallingForever(), this.PolicyWhichAnswers(_ => ToolCallingRequestDecision.CONTINUE) with { MaxToolCalls = 2 }, OfferOf(Tool()));

        Assert.That(this.starts.Select(start => start.IsLastRound), Is.EqualTo(new[] { false, false, true }));
    }

    [Test]
    public async Task TheCallerMayDeclareTheLastRound()
    {
        var run = await this.RunAsync(CallingForever(), this.PolicyWhichAnswers(start => start.Round < 3 ? ToolCallingRequestDecision.CONTINUE : ToolCallingRequestDecision.LastRound(NOTE)), OfferOf(Tool()));

        using (Assert.EnterMultipleScope())
        {
            Assert.That(run.Model.Requests, Is.EqualTo(new ScriptedRequest[] { new(1, null, true), new(2, null, true), new(3, NOTE, false) }));
            Assert.That(run.Text, Is.EqualTo(ANSWER));
        }
    }

    [Test]
    public async Task TheInstructionOfTheCallerComesBeforeTheOneOfTheLimit()
    {
        var run = await this.RunAsync(CallingForever(), this.PolicyWhichAnswers(start => start.IsLastRound ? ToolCallingRequestDecision.LastRound(NOTE) : ToolCallingRequestDecision.CONTINUE) with { MaxToolCalls = 1 }, OfferOf(Tool()));

        Assert.That(run.Model.Requests[^1], Is.EqualTo(new ScriptedRequest(2, NOTE, false)));
    }

    [Test]
    public async Task TheCallerMayEndTheRun()
    {
        var run = await this.RunAsync(CallingForever(), this.PolicyWhichAnswers(start => start.Round is 1 ? ToolCallingRequestDecision.CONTINUE : ToolCallingRequestDecision.STOP), OfferOf(ToolWithSource()));

        using (Assert.EnterMultipleScope())
        {
            Assert.That(run.Model.Requests, Has.Count.EqualTo(1));
            Assert.That(run.Text, Is.Empty, "The caller knows why it ends the run, so nothing stands in place of an answer.");
            Assert.That(run.EndsWithoutAnswer, Is.False);
            Assert.That(run.Chunks.SelectMany(chunk => chunk.Sources), Is.EqualTo(new[] { SOURCE }), "What the tools contributed stays.");
        }
    }

    [Test]
    public async Task AStopEndsTheWaitOfTheCaller()
    {
        var policy = new ToolCallingPolicy
        {
            BeforeRequestAsync = async (start, token) =>
            {
                if (start.Round is 1)
                    return ToolCallingRequestDecision.CONTINUE;

                // The run is paused, and then the user stops it:
                var pause = Task.Delay(Timeout.InfiniteTimeSpan, token);
                await this.stop.CancelAsync();
                await pause;
                return ToolCallingRequestDecision.CONTINUE;
            },
        };

        var run = await this.RunAsync(CallingForever(), policy, OfferOf(ToolWithSource()), token: this.stop.Token);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(run.Model.Requests, Has.Count.EqualTo(1));
            Assert.That(run.EndsWithoutAnswer, Is.False);
            Assert.That(run.Chunks.SelectMany(chunk => chunk.Sources), Is.EqualTo(new[] { SOURCE }));
        }
    }

    [Test]
    public async Task NothingIsSentAfterAStopWhichTheCallerMissed()
    {
        var policy = this.PolicyWhichAnswers(_ =>
        {
            this.stop.Cancel();
            return ToolCallingRequestDecision.CONTINUE;
        });

        var run = await this.RunAsync(CallingForever(), policy, OfferOf(Tool()), token: this.stop.Token);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(run.Model.Requests, Is.Empty);
            Assert.That(run.Chunks, Is.Empty);
        }
    }

    [Test]
    public void AnErrorOfTheCallerReachesTheCaller()
    {
        var policy = this.PolicyWhichAnswers(_ => throw new InvalidOperationException("The budget cannot be read."));

        Assert.That(async () => await this.RunAsync(CallingForever(), policy, OfferOf(Tool())), Throws.InvalidOperationException.With.Message.EqualTo("The budget cannot be read."));
    }

    [Test]
    public void ATimeoutOfTheCallerIsNoStop()
    {
        var policy = this.PolicyWhichAnswers(_ => throw new OperationCanceledException());

        Assert.That(async () => await this.RunAsync(CallingForever(), policy, OfferOf(Tool())), Throws.InstanceOf<OperationCanceledException>());
    }

    [TestCase("")]
    [TestCase(" ")]
    public void ALastRoundNeedsAnInstruction(string instruction) => Assert.That(() => ToolCallingRequestDecision.LastRound(instruction), Throws.ArgumentException);

    private ToolCallingPolicy PolicyWhichAnswers(Func<ToolCallingRequestStart, ToolCallingRequestDecision> answer) => new()
    {
        BeforeRequestAsync = (start, _) =>
        {
            this.starts.Add(start);
            return Task.FromResult(answer(start));
        },
    };

    private static TestTool ToolWithSource() => new(Definition(), execute: _ => new ToolExecutionResult { TextContent = RESULT, Sources = [SOURCE] });
}