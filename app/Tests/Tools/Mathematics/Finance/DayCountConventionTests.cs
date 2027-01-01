using System.Globalization;

using AIStudio.Tools.Mathematics.Finance;

using PeterO.Numbers;

namespace AIStudio.Tests.Tools.Mathematics.Finance;

/// <summary>
/// Checks the days between two dates against examples which somebody else computed.
/// </summary>
[TestFixture]
public sealed class DayCountConventionTests
{
    private static DateOnly Date(string text) => DateOnly.ParseExact(text, "yyyy-MM-dd", CultureInfo.InvariantCulture);

    private static ERational Years(DayCountConvention convention, string start, string end) => convention.YearsBetween(Date(start), Date(end));

    /// <summary>
    /// From https://support.microsoft.com/en-us/excel/functions/yearfrac-function and https://en.wikipedia.org/wiki/Day_count_convention.
    /// </summary>
    [TestCase(DayCountConvention.ACT_ACT, "2012-01-01", "2012-07-30", 0.57650273, TestName = "Excel, basis 1")]
    [TestCase(DayCountConvention.ACT_365, "2012-01-01", "2012-07-30", 0.57808219, TestName = "Excel, basis 3")]
    [TestCase(DayCountConvention.ACT_365, "2005-02-01", "2005-04-01", 59 / 365.0, TestName = "Wikipedia, act/365")]
    [TestCase(DayCountConvention.ACT_360, "2005-02-01", "2005-04-01", 59 / 360.0, TestName = "Wikipedia, act/360")]
    public void TheYearsAreThoseOfSpreadsheetsAndEncyclopedias(DayCountConvention convention, string start, string end, double expected) =>
        Assert.That(Years(convention, start, end).ToDouble(), Is.EqualTo(expected).Within(5e-9));

    /// <summary>
    /// From testActualActual of https://github.com/lballabio/QuantLib/blob/master/test-suite/daycounters.cpp, the cases with ActualActual::ISDA.
    /// </summary>
    [TestCase("2003-11-01", "2004-05-01", 0.497724380567)]
    [TestCase("1999-02-01", "1999-07-01", 0.410958904110)]
    [TestCase("1999-07-01", "2000-07-01", 1.001377348600)]
    [TestCase("2002-08-15", "2003-07-15", 0.915068493151)]
    [TestCase("2003-07-15", "2004-01-15", 0.504004790778)]
    [TestCase("1999-07-30", "2000-01-30", 0.503892506924)]
    [TestCase("2000-01-30", "2000-06-30", 0.415300546448)]
    public void TheDaysOfALeapYearAreDividedBy366(string start, string end, double expected) =>
        Assert.That(Years(DayCountConvention.ACT_ACT, start, end).ToDouble(), Is.EqualTo(expected).Within(5e-12));

    /// <summary>
    /// From testThirty360_EurobondBasis of the same file, which takes them from https://www.isda.org/2008/12/22/30-360-day-count-conventions/.
    /// </summary>
    [TestCase("2006-08-20", "2007-02-20", 180)]
    [TestCase("2006-02-28", "2006-08-31", 182)]
    [TestCase("2006-08-31", "2007-02-28", 178)]
    [TestCase("2007-08-31", "2008-02-29", 179)]
    [TestCase("2008-02-29", "2008-08-31", 181)]
    [TestCase("2006-01-31", "2006-02-28", 28)]
    [TestCase("2006-02-28", "2006-03-03", 5)]
    [TestCase("2006-09-30", "2006-10-31", 30)]
    [TestCase("2006-10-31", "2006-11-28", 28)]
    [TestCase("2007-02-26", "2008-02-29", 363)]
    [TestCase("2008-02-29", "2009-02-28", 359)]
    [TestCase("2008-02-28", "2008-03-31", 32)]
    public void EveryMonthHas30Days(string start, string end, int expectedDays) =>
        Assert.That(Years(DayCountConvention.THIRTY_E_360, start, end), Is.EqualTo(ERational.Create(expectedDays, 360)));

    [Test]
    public void TheSameDayIsNoTimeApart([Values] DayCountConvention convention) => Assert.That(Years(convention, "2024-02-29", "2024-02-29").IsZero, Is.True);

    /// <summary>
    /// The times of a long series come from the first payment, so no time may lie before the one of an earlier payment.
    /// </summary>
    [Test]
    public void ALaterDayIsNeverEarlier([Values] DayCountConvention convention)
    {
        var start = Date("2023-12-31");
        var times = Enumerable.Range(0, 1_500).Select(days => convention.YearsBetween(start, start.AddDays(days))).ToList();

        Assert.That(times, Is.Ordered.Ascending);
    }

    [Test]
    public void EveryConventionHasANameOfItsOwn() => Assert.That(Enum.GetValues<DayCountConvention>().Select(convention => convention.Name), Is.EqualTo(new[] { "act/365", "act/360", "act/act", "30E/360" }));

    [Test]
    public void TheEndMayNotComeFirst([Values] DayCountConvention convention) => Assert.That(() => Years(convention, "2024-02-29", "2024-02-28"), Throws.InstanceOf<ArgumentOutOfRangeException>());
}