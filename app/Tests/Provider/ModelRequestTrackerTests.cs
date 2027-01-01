using System.Net;

using AIStudio.Provider;
using AIStudio.Tests.Tools.Web;

namespace AIStudio.Tests.Provider;

/// <summary>
/// Checks how the time of a request is split into what it was spent on.
/// </summary>
[TestFixture]
public sealed class ModelRequestTrackerTests
{
    private ManualClock clock = null!;
    private ModelRequestTracker tracker = null!;

    [SetUp]
    public void StartAnew()
    {
        this.clock = new();
        this.tracker = new(this.clock);
    }

    [Test]
    public void EachPhaseGetsItsTime()
    {
        this.tracker.Start();
        this.Pass(3);
        this.tracker.Think();
        this.Pass(5);
        this.tracker.Write();
        this.Pass(7);

        Assert.That(this.tracker.Stop(), Is.EqualTo(Times(15, 3, 5, 7)));
    }

    [Test]
    public void ThinkingAndWritingMayTakeTurns()
    {
        this.tracker.Start();
        this.Pass(1);
        this.tracker.Think();
        this.Pass(2);
        this.tracker.Write();
        this.Pass(4);
        this.tracker.Think();
        this.tracker.Think();
        this.Pass(8);
        this.tracker.Write();
        this.Pass(16);

        Assert.That(this.tracker.Stop(), Is.EqualTo(Times(31, 1, 10, 20)));
    }

    [Test]
    public void ThePhasesAddUpToTheTotal()
    {
        // Steps which no clock divides evenly:
        this.tracker.Start();
        for (var step = 1; step <= 50; step++)
        {
            this.clock.Advance(TimeSpan.FromTicks(step * 7919 + 1));
            if (step % 3 is 0)
                this.tracker.Think();
            else if (step % 3 is 1 && step > 3)
                this.tracker.Write();
        }

        var times = this.tracker.Stop();
        Assert.That(times.Prefill + times.Thinking + times.Writing, Is.EqualTo(times.Total));
    }

    [Test]
    public void WithoutAnyOutputEverythingIsPrefill()
    {
        this.tracker.Start();
        this.Pass(9);

        Assert.That(this.tracker.Stop(), Is.EqualTo(Times(9, 9, null, null)));
    }

    [Test]
    public void AModelNobodySawThinkingHasNoThinkingTime()
    {
        this.tracker.Start();
        this.Pass(2);
        this.tracker.Write();
        this.Pass(1);

        Assert.That(this.tracker.Stop(), Is.EqualTo(Times(3, 2, null, 1)), "Null says that nobody knows, unlike 0.");
    }

    [Test]
    public void NothingCountsBetweenTwoRequests()
    {
        this.tracker.Start();
        this.Pass(1);
        this.tracker.Write();
        var first = this.tracker.Stop();
        this.Pass(10);

        // A tool call which a closed stream still announces, and somebody who asks for the times again:
        this.tracker.Write();
        this.tracker.Think();
        var again = this.tracker.Stop();

        this.tracker.Start();
        this.Pass(2);
        var second = this.tracker.Stop();

        using (Assert.EnterMultipleScope())
        {
            Assert.That(first, Is.EqualTo(Times(1, 1, null, 0)));
            Assert.That(again, Is.EqualTo(first));
            Assert.That(second, Is.EqualTo(Times(2, 2, null, null)));
        }
    }

    [Test]
    public void AFailedAttemptAndItsWaitAreNoPrefill()
    {
        this.tracker.Start();
        this.Pass(1);
        this.tracker.FailAttempt(HttpStatusCode.ServiceUnavailable);
        this.Pass(16);
        this.tracker.StartNextAttempt();
        this.Pass(2);
        this.tracker.FailAttempt(null);
        this.Pass(64);
        this.tracker.StartNextAttempt();
        this.Pass(3);
        this.tracker.Write();
        this.Pass(4);
        var times = this.tracker.Stop();

        using (Assert.EnterMultipleScope())
        {
            Assert.That(times, Is.EqualTo(Times(90, 3, null, 4)));
            Assert.That(this.tracker.FailedAttempts, Is.EqualTo(new ModelRequestFailedAttempt[]
            {
                new(HttpStatusCode.ServiceUnavailable, TimeSpan.FromSeconds(1), TimeSpan.FromSeconds(16)),
                new(null, TimeSpan.FromSeconds(2), TimeSpan.FromSeconds(64)),
            }));
        }
    }

    [Test]
    public void TheNextRequestInheritsNoFailure()
    {
        this.tracker.Start();
        this.tracker.FailAttempt(HttpStatusCode.TooManyRequests);
        this.tracker.StartNextAttempt();
        this.tracker.Fail(ModelRequestFailureKind.TIME_LIMIT);
        this.tracker.Stop();
        var failedAttempts = this.tracker.FailedAttempts;
        var failure = this.tracker.Failure;
        this.tracker.Start();

        using (Assert.EnterMultipleScope())
        {
            Assert.That(failedAttempts, Has.Count.EqualTo(1), "A report keeps what it got.");
            Assert.That(failure, Is.EqualTo(new ModelRequestFailure(ModelRequestFailureKind.TIME_LIMIT)));
            Assert.That(this.tracker.FailedAttempts, Is.Empty);
            Assert.That(this.tracker.Failure, Is.Null);
        }
    }

    [Test]
    public void AZeroWhichTheAnswerProvesWrongIsUnknown()
    {
        this.tracker.Start();
        this.tracker.Report(new(0, 0), new(TimeSpan.Zero, null));
        var beforeAnyOutput = this.tracker.OutputUsage;
        this.tracker.Write();
        var whileWriting = this.tracker.OutputUsage;
        this.tracker.Think();
        var afterThinking = this.tracker.OutputUsage;

        using (Assert.EnterMultipleScope())
        {
            Assert.That(beforeAnyOutput, Is.EqualTo(new OutputTokenUsage(0, 0)));
            Assert.That(whileWriting, Is.EqualTo(new OutputTokenUsage(null, 0)));
            Assert.That(afterThinking, Is.EqualTo(new OutputTokenUsage(null, null)));
            Assert.That(this.tracker.ServerTimings, Is.EqualTo(new ServerTimings(TimeSpan.Zero, null)), "A server may well have had no queue.");
        }
    }

    [Test]
    public void TheNextRequestInheritsNoNumbers()
    {
        this.tracker.Start();
        this.tracker.Report(new(12, 3), new(TimeSpan.FromSeconds(1), TimeSpan.FromSeconds(2)));
        this.tracker.Stop();
        var reported = this.tracker.OutputUsage;
        this.tracker.Start();

        using (Assert.EnterMultipleScope())
        {
            Assert.That(reported, Is.EqualTo(new OutputTokenUsage(12, 3)), "The numbers stay until the next request.");
            Assert.That(this.tracker.OutputUsage, Is.EqualTo(OutputTokenUsage.UNKNOWN));
            Assert.That(this.tracker.ServerTimings, Is.EqualTo(ServerTimings.UNKNOWN));
        }
    }

    private void Pass(int seconds) => this.clock.Advance(TimeSpan.FromSeconds(seconds));

    private static ModelRequestTimes Times(int total, int prefill, int? thinking, int? writing) => new(
        TimeSpan.FromSeconds(total),
        TimeSpan.FromSeconds(prefill),
        thinking is null ? null : TimeSpan.FromSeconds(thinking.Value),
        writing is null ? null : TimeSpan.FromSeconds(writing.Value));
}