using System.Globalization;

using AIStudio.Chat.Charts;

namespace AIStudio.Tests.Chat.Charts;

/// <summary>
/// Checks that a chart shows its times as the model wrote them, on every computer.
/// </summary>
[TestFixture]
public sealed class ChatChartTimeFormatTests
{
    [Test]
    public void TheWrittenTimesLoseOnlyTheirOffsets()
    {
        var times = ChatChartTimeFormat.WrittenTimes(["2026-03-01T08:00:00-05:00", "2026-03-01T10:30:00-05:00"]);
        Assert.That(times, Is.EqualTo(new[] { new DateTime(2026, 3, 1, 8, 0, 0), new DateTime(2026, 3, 1, 10, 30, 0) }));
    }

    [Test]
    public void DaylightSavingTimeKeepsTheMonths()
    {
        var times = ChatChartTimeFormat.WrittenTimes(["2026-03-01T00:00:00+01:00", "2026-04-01T00:00:00+02:00", "2026-11-01T00:00:00+01:00"]);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(times.Select(time => time.Month), Is.EqualTo(new[] { 3, 4, 11 }));
            Assert.That(ChatChartTimeFormat.AreDates(times), Is.True);
        }
    }

    [Test]
    public void TimesWhichNoLongerIncreaseAreShownInUtc()
    {
        // The hour in which the clock goes back, which it shows twice:
        var times = ChatChartTimeFormat.WrittenTimes(["2026-10-25T02:30:00+02:00", "2026-10-25T02:30:00+01:00"]);
        Assert.That(times, Is.EqualTo(new[] { new DateTime(2026, 10, 25, 0, 30, 0), new DateTime(2026, 10, 25, 1, 30, 0) }));
    }

    [TestCase("en-US", "3/1/2026")]
    [TestCase("de-DE", "01.03.2026")]
    public void DatesAreCategoriesInTheLanguageOfTheApp(string culture, string expected)
    {
        Assert.That(ChatChartTimeFormat.AsCategories(["2026-03-01T00:00:00Z", "2026-03-02T00:00:00Z"], CultureInfo.GetCultureInfo(culture))[0], Is.EqualTo(expected));
    }

    [Test]
    public void TimesAreCategoriesWithTheirTime()
    {
        Assert.That(ChatChartTimeFormat.AsCategories(["2026-03-01T08:00:00Z", "2026-03-01T17:30:00Z"], CultureInfo.GetCultureInfo("de-DE"))[1], Is.EqualTo("01.03.2026 17:30"));
    }
}