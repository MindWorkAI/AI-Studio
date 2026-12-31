using AIStudio.Tests.Tools.Web;
using AIStudio.Tools.ToolCallingSystem;
using AIStudio.Tools.ToolCallingSystem.ToolCallingImplementations.ScientificLiterature;

using Microsoft.Extensions.Logging.Abstractions;

namespace AIStudio.Tests.Tools.ToolCalling.ScientificLiterature;

/// <summary>
/// Checks what the test of a database makes of the answers, whatever the database is.
/// </summary>
[TestFixture]
public sealed class ScholarlyBackendTestTests
{
    private readonly ManualClock clock = new();
    private readonly List<ToolBackendPart> askedFor = [];

    [SetUp]
    public void ForgetRequests() => this.askedFor.Clear();

    [TestCase(null, ToolBackendCheckOutcome.AVAILABLE)]
    [TestCase(nameof(ScholarlyDatabaseFailure.UNREACHABLE), ToolBackendCheckOutcome.UNREACHABLE)]
    [TestCase(nameof(ScholarlyDatabaseFailure.TIMED_OUT), ToolBackendCheckOutcome.TIMED_OUT)]
    [TestCase(nameof(ScholarlyDatabaseFailure.ERROR), ToolBackendCheckOutcome.ERROR)]
    public async Task EveryPartIsAskedForWhateverTheOneBeforeSaid(string? failure, ToolBackendCheckOutcome expectedOutcome)
    {
        var result = await this.RunAsync(_ => failure is not null ? Task.FromException(new ScholarlyDatabaseException(Enum.Parse<ScholarlyDatabaseFailure>(failure), "PaperBase")) : Task.CompletedTask);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(result.PostponedBecause, Is.Empty);
            Assert.That(result.Checks, Is.EqualTo(new ToolBackendCheck[]
            {
                new() { Part = ToolBackendPart.SEARCH, Server = "api.paperbase.example.org", Outcome = expectedOutcome },
                new() { Part = ToolBackendPart.FULL_TEXTS, Server = "paperbase.example.org", Outcome = ToolBackendCheckOutcome.AVAILABLE },
            }));
        }
    }

    [TestCase(nameof(ScholarlyDatabaseFailure.ACCESS_REFUSED))]
    [TestCase(nameof(ScholarlyDatabaseFailure.ASKED_TO_WAIT))]
    [TestCase(nameof(ScholarlyDatabaseFailure.TOO_MANY_REQUESTS_WAITING))]
    public async Task ADatabaseWhichWantsNoRequestsEndsTheTest(string failure)
    {
        var result = await this.RunAsync(_ => Task.FromException(new ScholarlyDatabaseException(Enum.Parse<ScholarlyDatabaseFailure>(failure), "PaperBase", this.clock.GetUtcNow())));

        using (Assert.EnterMultipleScope())
        {
            Assert.That(result.Checks, Is.Empty);
            Assert.That(result.PostponedBecause, Does.Contain("PaperBase"));
            Assert.That(result.PostponedBecause.Contains("a filter in your network", StringComparison.Ordinal), Is.EqualTo(failure is nameof(ScholarlyDatabaseFailure.ACCESS_REFUSED)), "Only a refusal may come from the network of the user.");
            Assert.That(this.askedFor, Is.EqualTo(new[] { ToolBackendPart.SEARCH }));
        }
    }

    [Test]
    public async Task ATestWhichWaitsTooLongInLineIsPostponed()
    {
        var test = this.RunAsync(token => Task.Delay(Timeout.InfiniteTimeSpan, token));
        this.clock.WaitForTimer(ScholarlyBackendTest.MAX_DURATION);
        this.clock.Advance(ScholarlyBackendTest.MAX_DURATION);
        var result = await test;

        using (Assert.EnterMultipleScope())
        {
            Assert.That(result.Checks, Is.Empty);
            Assert.That(result.PostponedBecause, Does.StartWith("Too many requests are already waiting for PaperBase"));
        }
    }

    [Test]
    public async Task ACancelledTestHasNoResult()
    {
        using var cancellation = new CancellationTokenSource();
        var test = this.RunAsync(token => Task.Delay(Timeout.InfiniteTimeSpan, token), cancellation.Token);
        await cancellation.CancelAsync();

        await Assert.ThrowsAsync(Is.InstanceOf<OperationCanceledException>(), () => test);
    }

    [Test]
    public async Task AFailureNobodyExpectedLeavesTheDialogAlone()
    {
        var result = await this.RunAsync(_ => Task.FromException(new InvalidDataException("A text of the database.")));

        Assert.That(result.Checks.Select(check => check.Outcome), Is.EqualTo(new[] { ToolBackendCheckOutcome.ERROR, ToolBackendCheckOutcome.AVAILABLE }));
    }

    /// <summary>
    /// Tests a database whose server of the full texts always answers.
    /// </summary>
    private Task<ToolBackendTestResult> RunAsync(Func<CancellationToken, Task> askSearchAsync, CancellationToken token = default) => ScholarlyBackendTest.RunAsync("PaperBase",
    [
        new(ToolBackendPart.SEARCH, "api.paperbase.example.org", requestToken => this.AskAsync(ToolBackendPart.SEARCH, askSearchAsync, requestToken)),
        new(ToolBackendPart.FULL_TEXTS, "paperbase.example.org", requestToken => this.AskAsync(ToolBackendPart.FULL_TEXTS, _ => Task.CompletedTask, requestToken)),
    ], this.clock, NullLogger.Instance, token);

    private Task AskAsync(ToolBackendPart part, Func<CancellationToken, Task> askAsync, CancellationToken token)
    {
        this.askedFor.Add(part);
        return askAsync(token);
    }
}