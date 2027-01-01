using System.Globalization;

using AIStudio.Tools.Mathematics.Finance;

using PeterO.Numbers;

namespace AIStudio.Tests.Tools.Mathematics.Finance;

/// <summary>
/// Checks the time between two dates as the annual percentage rate of charge measures it.
/// </summary>
/// <remarks>
/// The first cases are those of the study "Annual Percentage Rate of Charge (APRC) - examples of calculation" for the European
/// Commission, example 2, see https://commission.europa.eu/system/files/2016-11/aprc-examples-calculation_en.pdf.
/// </remarks>
[TestFixture]
public sealed class ConsumerCreditTimeTests
{
    private static DateOnly Date(string text) => DateOnly.ParseExact(text, "yyyy-MM-dd", CultureInfo.InvariantCulture);

    private static ERational Sum(int units, int unitsPerYear, int days, int daysOfYear) => ERational.Create(units, unitsPerYear) + ERational.Create(days, daysOfYear);

    [TestCase(12, "2012-01-12", "2012-02-15", 1, 12, 3, 365, TestName = "Study, case 1: the year which ends on 2012-01-15 has 365 days")]
    [TestCase(12, "2013-01-12", "2013-02-15", 1, 12, 3, 366, TestName = "Study, case 2: the year which ends on 2013-01-15 has a leap day")]
    [TestCase(1, "2012-01-12", "2012-02-15", 0, 1, 34, 365, TestName = "Study, case 3: yearly payments count no months")]
    [TestCase(1, "2012-01-12", "2031-02-15", 19, 1, 34, 365, TestName = "Study, case 3: the last payment")]
    [TestCase(12, "2024-01-31", "2024-02-29", 0, 12, 29, 366, TestName = "A month earlier than the last day of February is a day before the start")]
    [TestCase(12, "2024-01-29", "2024-02-29", 1, 12, 0, 366, TestName = "A whole month leaves no days")]
    [TestCase(4, "2024-01-01", "2024-06-04", 5, 12, 3, 365, TestName = "Quarters count whole months, too")]
    [TestCase(52, "2024-01-01", "2024-01-17", 2, 52, 2, 365, TestName = "Weeks leave less than seven days")]
    [TestCase(12, "2024-05-31", "2024-05-31", 0, 12, 0, 366, TestName = "The same day is no time apart")]
    public void WholePeriodsAreCountedBackwardsAndThenTheDays(int periodsPerYear, string start, string end, int units, int unitsPerYear, int days, int daysOfYear)
    {
        var rhythm = PaymentRhythm.TryOf(periodsPerYear, out var known) ? known : throw new AssertionException("There is no such rhythm.");

        Assert.That(ConsumerCreditTime.YearsBetween(Date(start), Date(end), rhythm).CompareTo(Sum(units, unitsPerYear, days, daysOfYear)), Is.Zero);
    }

    [Test]
    public void TheEndMayNotComeFirst([Values(1, 12, 52)] int periodsPerYear)
    {
        var rhythm = PaymentRhythm.TryOf(periodsPerYear, out var known) ? known : throw new AssertionException("There is no such rhythm.");

        Assert.That(() => ConsumerCreditTime.YearsBetween(Date("2024-03-01"), Date("2024-02-29"), rhythm), Throws.InstanceOf<ArgumentOutOfRangeException>());
    }
}