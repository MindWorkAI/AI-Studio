using System.Net;
using System.Net.Http.Headers;

using AIStudio.Tools.Web;

namespace AIStudio.Tests.Tools.Web;

/// <summary>
/// Checks that the requests to a service with limits keep its limits, and that nobody waits forever.
/// </summary>
[TestFixture]
public sealed class ServiceRequestGateTests
{
    private static readonly TimeSpan INTERVAL = TimeSpan.FromSeconds(3);
    private static readonly TimeSpan ALMOST = TimeSpan.FromMilliseconds(1);
    private static readonly TimeSpan PATIENCE = TimeSpan.FromSeconds(10);

    private ManualClock clock = new();
    private ServiceRequestGate gate = null!;

    [SetUp]
    public void CreateGate()
    {
        this.clock = new ManualClock();
        this.gate = new ServiceRequestGate(INTERVAL, this.clock);
    }

    [Test]
    public async Task TheFirstRequestStartsAtOnce()
    {
        var waits = 0;
        using var turn = await this.gate.EnterAsync(() => waits++, CancellationToken.None).WaitAsync(PATIENCE);

        Assert.That(waits, Is.Zero, "Nobody has to be told about a wait which never happens.");
    }

    [Test]
    public async Task TheNextRequestWaitsForTheInterval()
    {
        (await this.EnterAsync()).Dispose();

        var waits = 0;
        var next = this.gate.EnterAsync(() => waits++, CancellationToken.None);
        this.clock.Advance(INTERVAL - ALMOST);
        var startedTooEarly = next.IsCompleted;
        this.clock.Advance(ALMOST);
        using var turn = await next.WaitAsync(PATIENCE);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(startedTooEarly, Is.False);
            Assert.That(waits, Is.EqualTo(1));
        }
    }

    [Test]
    public async Task TheIntervalCountsFromTheStartOfTheRequestBefore()
    {
        var first = await this.EnterAsync();
        this.clock.Advance(INTERVAL);
        first.Dispose();

        var next = this.gate.EnterAsync(null, CancellationToken.None);

        Assert.That(next.IsCompletedSuccessfully, Is.True, "The request before took longer than the interval, so nothing is left to wait for.");
        (await next).Dispose();
    }

    [Test]
    public async Task OnlyOneRequestRunsAtATime()
    {
        var first = await this.EnterAsync();
        var next = this.gate.EnterAsync(null, CancellationToken.None);
        this.clock.Advance(INTERVAL * 5);
        var ranAtTheSameTime = next.IsCompleted;

        first.Dispose();
        using var turn = await next.WaitAsync(PATIENCE);

        Assert.That(ranAtTheSameTime, Is.False, "The response before is still being read, so its connection is still open.");
    }

    [Test]
    public async Task RequestsStartInTheOrderInWhichTheyArrived()
    {
        var first = await this.EnterAsync();
        var second = this.gate.EnterAsync(null, CancellationToken.None);
        var third = this.gate.EnterAsync(null, CancellationToken.None);

        first.Dispose();
        this.clock.WaitForTimer(INTERVAL);
        this.clock.Advance(INTERVAL);
        var secondTurn = await second.WaitAsync(PATIENCE);
        var thirdOvertook = third.IsCompleted;

        secondTurn.Dispose();
        this.clock.WaitForTimer(INTERVAL);
        this.clock.Advance(INTERVAL);
        using var thirdTurn = await third.WaitAsync(PATIENCE);

        Assert.That(thirdOvertook, Is.False);
    }

    [Test]
    public async Task ACancelledRequestLeavesTheLine()
    {
        using var cancellation = new CancellationTokenSource();
        var first = await this.EnterAsync();
        var cancelled = this.gate.EnterAsync(null, cancellation.Token);
        var next = this.gate.EnterAsync(null, CancellationToken.None);

        await cancellation.CancelAsync();
        Assert.That(async () => await cancelled.WaitAsync(PATIENCE), Throws.InstanceOf<OperationCanceledException>());

        this.clock.Advance(INTERVAL);
        first.Dispose();
        using var turn = await next.WaitAsync(PATIENCE);
    }

    [Test]
    public async Task ARequestCancelledDuringTheIntervalGivesItsTurnBack()
    {
        using var cancellation = new CancellationTokenSource();
        (await this.EnterAsync()).Dispose();
        var cancelled = this.gate.EnterAsync(null, cancellation.Token);

        await cancellation.CancelAsync();
        Assert.That(async () => await cancelled.WaitAsync(PATIENCE), Throws.InstanceOf<OperationCanceledException>());

        this.clock.Advance(INTERVAL);
        using var turn = await this.EnterAsync();
    }

    [Test]
    public async Task NobodyWaitsLongerThanAMinute()
    {
        using var first = await this.EnterAsync();
        var next = this.gate.EnterAsync(null, CancellationToken.None);

        this.clock.Advance(ServiceRequestGate.MAX_WAIT);

        var refusal = await ExpectRefusalAsync(next.WaitAsync(PATIENCE));
        using (Assert.EnterMultipleScope())
        {
            Assert.That(refusal.Reason, Is.EqualTo(ServiceRequestRefusal.TOO_MANY_REQUESTS_WAITING));
            Assert.That(refusal.AvailableAt, Is.Null, "Nobody knows how long the requests ahead take.");
        }
    }

    [Test]
    public async Task ARefusedAccessPausesTheServiceForAnHour()
    {
        await this.AnswerWithAsync(HttpStatusCode.Forbidden, null);
        var refusal = await ExpectRefusalAsync(this.EnterAsync());

        this.clock.Advance(ServiceRequestGate.PAUSE_AFTER_FORBIDDEN);
        using var turn = await this.EnterAsync();

        using (Assert.EnterMultipleScope())
        {
            Assert.That(refusal.Reason, Is.EqualTo(ServiceRequestRefusal.SERVICE_REFUSED_ACCESS));
            Assert.That(refusal.AvailableAt, Is.EqualTo(this.clock.GetUtcNow()));
        }
    }

    [TestCase(HttpStatusCode.TooManyRequests)]
    [TestCase(HttpStatusCode.ServiceUnavailable)]
    public async Task AServiceWhichNamesNoTimeIsLeftAloneForAMinute(HttpStatusCode statusCode)
    {
        await this.AnswerWithAsync(statusCode, null);
        var refusal = await ExpectRefusalAsync(this.EnterAsync());

        using (Assert.EnterMultipleScope())
        {
            Assert.That(refusal.Reason, Is.EqualTo(ServiceRequestRefusal.SERVICE_ASKED_TO_WAIT));
            Assert.That(refusal.AvailableAt, Is.EqualTo(this.clock.GetUtcNow() + ServiceRequestGate.DEFAULT_PAUSE));
        }
    }

    [Test]
    public async Task TheServiceSaysInSecondsWhenToAskAgain()
    {
        await this.AnswerWithAsync(HttpStatusCode.TooManyRequests, new RetryConditionHeaderValue(TimeSpan.FromMinutes(10)));

        Assert.That((await ExpectRefusalAsync(this.EnterAsync())).AvailableAt, Is.EqualTo(this.clock.GetUtcNow() + TimeSpan.FromMinutes(10)));
    }

    [Test]
    public async Task TheServiceSaysByADateWhenToAskAgain()
    {
        var date = this.clock.GetUtcNow() + TimeSpan.FromMinutes(20);
        await this.AnswerWithAsync(HttpStatusCode.ServiceUnavailable, new RetryConditionHeaderValue(date));

        Assert.That((await ExpectRefusalAsync(this.EnterAsync())).AvailableAt, Is.EqualTo(date));
    }

    [Test]
    public async Task ADateInThePastCountsAsNone()
    {
        await this.AnswerWithAsync(HttpStatusCode.TooManyRequests, new RetryConditionHeaderValue(this.clock.GetUtcNow() - TimeSpan.FromHours(1)));

        Assert.That((await ExpectRefusalAsync(this.EnterAsync())).AvailableAt, Is.EqualTo(this.clock.GetUtcNow() + ServiceRequestGate.DEFAULT_PAUSE), "The clocks of both computers may differ.");
    }

    [Test]
    public async Task AVeryLongPauseEndsAfterADay()
    {
        await this.AnswerWithAsync(HttpStatusCode.TooManyRequests, new RetryConditionHeaderValue(TimeSpan.FromDays(400)));

        Assert.That((await ExpectRefusalAsync(this.EnterAsync())).AvailableAt, Is.EqualTo(this.clock.GetUtcNow() + ServiceRequestGate.MAX_PAUSE));
    }

    [Test]
    public async Task AShortPauseIsWaitedOut()
    {
        await this.AnswerWithAsync(HttpStatusCode.TooManyRequests, new RetryConditionHeaderValue(TimeSpan.FromSeconds(20)));

        var next = this.gate.EnterAsync(null, CancellationToken.None);
        this.clock.Advance(TimeSpan.FromSeconds(20) - ALMOST);
        var startedTooEarly = next.IsCompleted;
        this.clock.Advance(ALMOST);
        using var turn = await next.WaitAsync(PATIENCE);

        Assert.That(startedTooEarly, Is.False);
    }

    [Test]
    public async Task WhoeverWaitsInLineHearsOfALongPauseAtOnce()
    {
        var first = await this.EnterAsync();
        var second = this.gate.EnterAsync(null, CancellationToken.None);
        var third = this.gate.EnterAsync(null, CancellationToken.None);

        first.ReportStatus(HttpStatusCode.Forbidden, null);
        first.Dispose();

        using (Assert.EnterMultipleScope())
        {
            Assert.That(async () => await second.WaitAsync(PATIENCE), Throws.TypeOf<ServiceRequestRefusedException>());
            Assert.That(async () => await third.WaitAsync(PATIENCE), Throws.TypeOf<ServiceRequestRefusedException>());
        }
    }

    [Test]
    public async Task WhoeverReportsAStatusLearnsWhenThePauseEnds()
    {
        using var turn = await this.EnterAsync();
        var pause = turn.ReportStatus(HttpStatusCode.Forbidden, null);
        var shorterPause = turn.ReportStatus(HttpStatusCode.TooManyRequests, null);
        var noPause = turn.ReportStatus(HttpStatusCode.NotFound, null);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(pause, Is.EqualTo(this.clock.GetUtcNow() + ServiceRequestGate.PAUSE_AFTER_FORBIDDEN));
            Assert.That(shorterPause, Is.EqualTo(pause), "A shorter pause does not end the longer one.");
            Assert.That(noPause, Is.Null);
        }
    }

    [TestCase(HttpStatusCode.BadRequest)]
    [TestCase(HttpStatusCode.NotFound)]
    [TestCase(HttpStatusCode.InternalServerError)]
    public async Task OtherErrorsDoNotPauseTheService(HttpStatusCode statusCode)
    {
        await this.AnswerWithAsync(statusCode, null);
        this.clock.Advance(INTERVAL);

        using var turn = await this.EnterAsync();
    }

    [Test]
    public async Task ATurnEndsOnlyOnce()
    {
        var first = await this.EnterAsync();
        first.Dispose();
        this.clock.Advance(INTERVAL);
        using var second = await this.EnterAsync();

        first.Dispose();
        this.clock.Advance(INTERVAL);

        Assert.That(this.gate.EnterAsync(null, CancellationToken.None).IsCompleted, Is.False, "Ending a turn twice must not let two requests run at the same time.");
    }

    private Task<ServiceRequestTurn> EnterAsync() => this.gate.EnterAsync(null, CancellationToken.None).WaitAsync(PATIENCE);

    private async Task AnswerWithAsync(HttpStatusCode statusCode, RetryConditionHeaderValue? retryAfter)
    {
        using var turn = await this.EnterAsync();
        turn.ReportStatus(statusCode, retryAfter);
    }

    private static async Task<ServiceRequestRefusedException> ExpectRefusalAsync(Task<ServiceRequestTurn> request)
    {
        try
        {
            (await request).Dispose();
        }
        catch (ServiceRequestRefusedException refusal)
        {
            return refusal;
        }

        throw new AssertionException("The request started.");
    }
}