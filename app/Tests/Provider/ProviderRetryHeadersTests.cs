using System.Net;

using AIStudio.Provider;
using AIStudio.Tests.Tools.Web;

namespace AIStudio.Tests.Provider;

/// <summary>
/// Checks what AI Studio reads from the headers of a provider which could not answer a request.
/// </summary>
[TestFixture]
public sealed class ProviderRetryHeadersTests
{
    private const string RETRY_AFTER = "Retry-After";
    private const string RETRY_AFTER_MILLISECONDS = "retry-after-ms";
    private const string SHOULD_RETRY = "x-should-retry";

    private readonly ManualClock clock = new();

    [Test]
    public void NoHeaderMeansNoTime()
    {
        using var response = new HttpResponseMessage(HttpStatusCode.ServiceUnavailable);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(response.Headers.GetRequestedWait(this.clock), Is.Null);
            Assert.That(response.Headers.RefusesRetry, Is.False);
        }
    }

    [TestCase(RETRY_AFTER, "20", 20_000)]
    [TestCase(RETRY_AFTER_MILLISECONDS, "1500", 1_500)]
    [TestCase(RETRY_AFTER_MILLISECONDS, "12.5", 12.5)]
    public void ADurationIsRead(string header, string value, double milliseconds) => Assert.That(this.ReadWait(header, value), Is.EqualTo(TimeSpan.FromMilliseconds(milliseconds)));

    [TestCase(RETRY_AFTER, "0")]
    [TestCase(RETRY_AFTER, "-5")]
    [TestCase(RETRY_AFTER, "soon")]
    [TestCase(RETRY_AFTER, "")]
    [TestCase(RETRY_AFTER_MILLISECONDS, "0")]
    [TestCase(RETRY_AFTER_MILLISECONDS, "-20")]
    [TestCase(RETRY_AFTER_MILLISECONDS, "NaN")]
    [TestCase(RETRY_AFTER_MILLISECONDS, "soon")]
    public void WhatNamesNoTimeAheadIsIgnored(string header, string value) => Assert.That(this.ReadWait(header, value), Is.Null);

    [Test]
    public void ADateCountsFromNow()
    {
        var now = this.clock.GetUtcNow();

        using (Assert.EnterMultipleScope())
        {
            Assert.That(this.ReadWait(RETRY_AFTER, now.AddSeconds(45).ToString("R")), Is.EqualTo(TimeSpan.FromSeconds(45)));
            Assert.That(this.ReadWait(RETRY_AFTER, now.AddSeconds(-45).ToString("R")), Is.Null, "A date in the past says nothing.");
        }
    }

    [TestCase(RETRY_AFTER, "Fri, 31 Dec 9999 23:59:59 GMT")]
    [TestCase(RETRY_AFTER, "2147483647")]
    [TestCase(RETRY_AFTER_MILLISECONDS, "1e300")]
    [TestCase(RETRY_AFTER_MILLISECONDS, "Infinity")]
    public void AnAbsurdTimeStaysWithinACalendar(string header, string value) => Assert.That(this.ReadWait(header, value), Is.EqualTo(ProviderRetryHeaders.MAX_NAMED_WAIT));

    [Test]
    public void TheExactTimeWinsOverTheRoundedOne()
    {
        using var response = new HttpResponseMessage(HttpStatusCode.TooManyRequests);
        response.Headers.TryAddWithoutValidation(RETRY_AFTER, "2");
        response.Headers.TryAddWithoutValidation(RETRY_AFTER_MILLISECONDS, "1250");

        Assert.That(response.Headers.GetRequestedWait(this.clock), Is.EqualTo(TimeSpan.FromMilliseconds(1_250)));
    }

    [Test]
    public void AnUnreadableExactTimeLeavesTheRoundedOne()
    {
        using var response = new HttpResponseMessage(HttpStatusCode.TooManyRequests);
        response.Headers.TryAddWithoutValidation(RETRY_AFTER, "2");
        response.Headers.TryAddWithoutValidation(RETRY_AFTER_MILLISECONDS, "soon");

        Assert.That(response.Headers.GetRequestedWait(this.clock), Is.EqualTo(TimeSpan.FromSeconds(2)));
    }

    [TestCase("false", true)]
    [TestCase("False", true)]
    [TestCase("true", false)]
    [TestCase("maybe", false)]
    public void OnlyAClearNoRefusesAnotherAttempt(string value, bool refuses)
    {
        using var response = new HttpResponseMessage(HttpStatusCode.TooManyRequests);
        response.Headers.TryAddWithoutValidation(SHOULD_RETRY, value);

        Assert.That(response.Headers.RefusesRetry, Is.EqualTo(refuses));
    }

    private TimeSpan? ReadWait(string header, string value)
    {
        using var response = new HttpResponseMessage(HttpStatusCode.TooManyRequests);
        response.Headers.TryAddWithoutValidation(header, value);
        return response.Headers.GetRequestedWait(this.clock);
    }
}