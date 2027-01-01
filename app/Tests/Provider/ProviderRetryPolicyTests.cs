using System.Net;

using AIStudio.Provider;

namespace AIStudio.Tests.Provider;

/// <summary>
/// Checks when a request goes out again after a provider could not answer it.
/// </summary>
[TestFixture]
public sealed class ProviderRetryPolicyTests
{
    private static readonly TimeSpan PLENTY_OF_TIME = TimeSpan.FromHours(1);

    [TestCase(408)]
    [TestCase(429)]
    [TestCase(500)]
    [TestCase(502)]
    [TestCase(503)]
    [TestCase(504)]
    [TestCase(529)]
    [TestCase(599)]
    public void ATemporaryProblemIsWorthAnotherAttempt(int statusCode) => Assert.That(Decide(statusCode).Wait, Is.EqualTo(ProviderRetryPolicy.DELAYS[0]));

    [TestCase(400)]
    [TestCase(401)]
    [TestCase(403)]
    [TestCase(404)]
    [TestCase(413)]
    [TestCase(422)]
    [TestCase(501)]
    public void AnAnswerWhichStaysTheSameEndsTheRequest(int statusCode) => Assert.That(Decide(statusCode), Is.EqualTo(ProviderRetryDecision.GIVE_UP));

    [TestCase(429)]
    [TestCase(500)]
    [TestCase(503)]
    public void AProviderWhichRefusesAnotherAttemptIsNotAskedAgain(int statusCode) => Assert.That(Decide(statusCode, refusesRetry: true), Is.EqualTo(ProviderRetryDecision.GIVE_UP));

    [Test]
    public void TheWaitsGrowAndNoneFollowsTheLastAttempt()
    {
        var waits = Enumerable.Range(1, ProviderRetryPolicy.MAX_ATTEMPTS).Select(failedAttempts => Decide(503, failedAttempts: failedAttempts).Wait?.TotalSeconds);

        Assert.That(waits, Is.EqualTo(new double?[] { 16, 64, 90, 90, 90, null }));
    }

    [Test]
    public void ThereIsAWaitBetweenAllAttempts() => Assert.That(ProviderRetryPolicy.DELAYS, Has.Count.EqualTo(ProviderRetryPolicy.MAX_ATTEMPTS - 1));

    [Test]
    public void TheFirstWaitFollowsTheProvider()
    {
        using (Assert.EnterMultipleScope())
        {
            Assert.That(Decide(429, requestedSeconds: 1).Wait, Is.EqualTo(TimeSpan.FromSeconds(1)));
            Assert.That(Decide(429, requestedSeconds: 100).Wait, Is.EqualTo(TimeSpan.FromSeconds(100)));
        }
    }

    [Test]
    public void AProviderWhichNamesOneSecondEachTimeDoesNotUseUpAllAttempts()
    {
        var waits = Enumerable.Range(1, ProviderRetryPolicy.MAX_ATTEMPTS).Select(failedAttempts => Decide(429, requestedSeconds: 1, failedAttempts: failedAttempts).Wait?.TotalSeconds);

        Assert.That(waits, Is.EqualTo(new double?[] { 1, 16, 64, 90, 90, null }));
    }

    [Test]
    public void ALongerTimeOfTheProviderCountsLaterAsWell() => Assert.That(Decide(503, requestedSeconds: 110, failedAttempts: 3).Wait, Is.EqualTo(TimeSpan.FromSeconds(110)));

    [Test]
    public void TheLongestTimeAProviderMayAskForStillCounts()
    {
        using (Assert.EnterMultipleScope())
        {
            Assert.That(Decide(429, requestedSeconds: 120).Wait, Is.EqualTo(TimeSpan.FromMinutes(2)));
            Assert.That(Decide(429, requestedSeconds: 121), Is.EqualTo(new ProviderRetryDecision(null, TimeSpan.FromSeconds(121))));
        }
    }

    [Test]
    public void ATimeTooFarAheadIsNamedAfterTheLastAttemptAsWell() => Assert.That(Decide(429, requestedSeconds: 3_600, failedAttempts: ProviderRetryPolicy.MAX_ATTEMPTS).AvailableIn, Is.EqualTo(TimeSpan.FromHours(1)));

    [Test]
    public void AWaitWhichDoesNotFitIntoTheTimeLimitEndsTheRequest()
    {
        using (Assert.EnterMultipleScope())
        {
            Assert.That(Decide(503, remainingSeconds: 17).Wait, Is.EqualTo(TimeSpan.FromSeconds(16)));
            Assert.That(Decide(503, remainingSeconds: 16), Is.EqualTo(ProviderRetryDecision.GIVE_UP), "A timeout would hide that the provider is overloaded.");
            Assert.That(Decide(503, requestedSeconds: 30, remainingSeconds: 20), Is.EqualTo(new ProviderRetryDecision(null, TimeSpan.FromSeconds(30))));
            Assert.That(Decide(503, remainingSeconds: -1), Is.EqualTo(ProviderRetryDecision.GIVE_UP));
        }
    }

    [Test]
    public void ChanceOnlyMakesAWaitLonger()
    {
        using (Assert.EnterMultipleScope())
        {
            Assert.That(Decide(503, random: 0.5).Wait, Is.EqualTo(TimeSpan.FromSeconds(18)));
            Assert.That(Decide(429, requestedSeconds: 100, random: 1).Wait, Is.EqualTo(TimeSpan.FromSeconds(125)), "Never earlier than the provider asked for.");
            Assert.That(Decide(503, remainingSeconds: 18, random: 1), Is.EqualTo(ProviderRetryDecision.GIVE_UP));
        }
    }

    private static ProviderRetryDecision Decide(int statusCode, bool refusesRetry = false, double? requestedSeconds = null, int failedAttempts = 1, double? remainingSeconds = null, double random = 0) => ProviderRetryPolicy.Decide(
        (HttpStatusCode)statusCode,
        refusesRetry,
        requestedSeconds is { } requested ? TimeSpan.FromSeconds(requested) : null,
        failedAttempts,
        remainingSeconds is { } remaining ? TimeSpan.FromSeconds(remaining) : PLENTY_OF_TIME,
        random);
}