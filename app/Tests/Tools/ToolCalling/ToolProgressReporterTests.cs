using AIStudio.Chat;
using AIStudio.Tools.PluginSystem;
using AIStudio.Tools.ToolCallingSystem;
using AIStudio.Tools.ToolCallingSystem.Harness;

namespace AIStudio.Tests.Tools.ToolCalling;

/// <summary>
/// Checks what the user sees of a tool which reports how far it has got.
/// </summary>
[TestFixture]
public sealed class ToolProgressReporterTests
{
    private const string PREPARING = "Preparing audio";
    private const string TRANSCRIBING = "Transcribing";

    private readonly ManualTime time = new();

    private ContentText answer = new();

    private int renderCount;

    [SetUp]
    public void CreateAnswer()
    {
        this.renderCount = 0;
        this.answer = new ContentText
        {
            ToolRuntimeStatus = new ToolRuntimeStatus { IsRunning = true, ToolNames = ["Some tool"] },
            StreamingEvent = () =>
            {
                this.renderCount++;
                return Task.CompletedTask;
            },
        };
    }

    [Test]
    public void ANewPhaseShowsAtOnceAndANewShareOncePerSecond()
    {
        using var reporter = new ToolProgressReporter(this.answer, this.time);

        reporter.Report(new ToolProgress(PREPARING, 0));
        reporter.Report(new ToolProgress(PREPARING, 0.1));
        var rightAfterwards = this.answer.ToolRuntimeStatus.Progress;

        this.time.Advance(TimeSpan.FromSeconds(1));
        reporter.Report(new ToolProgress(PREPARING, 0.42));
        var aSecondLater = this.answer.ToolRuntimeStatus.Progress;

        reporter.Report(new ToolProgress(TRANSCRIBING));
        using (Assert.EnterMultipleScope())
        {
            Assert.That(rightAfterwards, Is.EqualTo($"{PREPARING} ({Percent(0)})"), "The runtime reports many times a second, and each report renders the block.");
            Assert.That(aSecondLater, Is.EqualTo($"{PREPARING} ({Percent(0.42)})"));
            Assert.That(this.answer.ToolRuntimeStatus.Progress, Is.EqualTo(TRANSCRIBING), "Nobody knows how far a provider has got, so there is no share to show.");
            Assert.That(this.renderCount, Is.EqualTo(3));
        }
    }

    [Test]
    public void TheProgressEndsWithTheCall()
    {
        var reporter = new ToolProgressReporter(this.answer, this.time);
        reporter.Report(new ToolProgress(PREPARING, 0.5));

        reporter.Dispose();
        reporter.Report(new ToolProgress(TRANSCRIBING));

        Assert.That(this.answer.ToolRuntimeStatus.Progress, Is.Empty, "The next tool of the round must not show the progress of the one before.");
    }

    [Test]
    public void ACallNobodySeesReportsIntoTheVoid()
    {
        using var reporter = new ToolProgressReporter(null, this.time);

        reporter.Report(new ToolProgress(PREPARING, 0.5));

        Assert.That(this.renderCount, Is.Zero);
    }

    private static string Percent(double share) => share.ToString("P0", I18N.I.Culture);

    private sealed class ManualTime : TimeProvider
    {
        private long timestamp;

        public override long TimestampFrequency => TimeSpan.TicksPerSecond;

        public override long GetTimestamp() => this.timestamp;

        public void Advance(TimeSpan duration) => this.timestamp += duration.Ticks;
    }
}